// Express application: built site, /api, /mcp, with per-IP rate limits and request size limits.

import { existsSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import express, { type ErrorRequestHandler, type RequestHandler } from 'express';
import { rateLimit } from 'express-rate-limit';
import { z } from 'zod';
import { adminRouter, type AdminOptions } from './admin.ts';
import { apiRouter, tooManyRequests } from './api.ts';
import type { Config } from './config.ts';
import { ServiceError } from './errors.ts';
import { guideRouter, type GuideOptions } from './guide.ts';
import { mcpRouter } from './mcp.ts';
import { StatsStore } from './stats.ts';
import type { Context } from './tour.ts';

export type AppOptions = Pick<Config, 'trustProxy' | 'maxStreamsPerIp' | 'bodyLimit'> & {
  rateLimits: Pick<Config['rateLimits'], 'site' | 'api' | 'mcp' | 'newVisits'>;
  /** Built site (Vite's dist/). Not served if it does not exist (development: Vite serves the site). */
  siteDir?: URL;
  /** AI guide. Disabled when absent. */
  guide?: GuideOptions;
  /** Audience counters. In memory when not given (tests). */
  stats?: StatsStore;
  /** Admin API of the knowledge base. Not mounted when absent (no ADMIN_TOKEN or no knowledge base). */
  admin?: AdminOptions;
};

const NO_GUIDE: GuideOptions = { model: null, tools: null, maxTokens: 0, rateLimits: { perIp: 1, perVisit: 1 } };

export function createApp(ctx: Context, options: AppOptions): express.Express {
  const app = express();
  app.disable('x-powered-by');
  app.set('trust proxy', options.trustProxy);
  app.use(securityHeaders);

  const limit = (perMinute: number) =>
    rateLimit({ windowMs: 60_000, limit: perMinute, standardHeaders: 'draft-8', legacyHeaders: false, handler: tooManyRequests });
  const json = express.json({ limit: options.bodyLimit });

  app.use('/mcp', mcpCors, limit(options.rateLimits.mcp), json, mcpRouter(ctx));
  app.use(
    '/api',
    limit(options.rateLimits.api),
    json,
    guideRouter(ctx, options.guide ?? NO_GUIDE),
    ...(options.admin ? [adminRouter(options.admin)] : []),
    apiRouter(ctx, {
      maxStreamsPerIp: options.maxStreamsPerIp,
      newVisitsPerMinute: options.rateLimits.newVisits,
      stats: options.stats ?? new StatsStore(),
    }),
  );
  app.use('/api', (_req, res) => {
    res.status(404).json({ error: 'not_found', message: 'Route inconnue.' });
  });

  if (options.siteDir && existsSync(options.siteDir)) {
    const dir = fileURLToPath(options.siteDir);
    app.use(
      limit(options.rateLimits.site),
      express.static(dir, {
        // /stats serves stats.html (the public statistics page).
        extensions: ['html'],
        setHeaders: (res, path) => {
          // Vite's hashed bundles never change; everything else is revalidated.
          res.set('Cache-Control', path.includes('/assets/') ? 'public, max-age=31536000, immutable' : 'no-cache');
        },
      }),
    );
  }

  app.use(errorHandler);
  return app;
}

const securityHeaders: RequestHandler = (_req, res, next) => {
  res.set({
    'X-Content-Type-Options': 'nosniff',
    'Referrer-Policy': 'strict-origin-when-cross-origin',
    'X-Frame-Options': 'SAMEORIGIN',
  });
  next();
};

/** The MCP endpoint is public and uses no cookies: any origin may call it (browser-based MCP clients). */
const mcpCors: RequestHandler = (req, res, next) => {
  res.set({
    'Access-Control-Allow-Origin': '*',
    'Access-Control-Allow-Methods': 'POST, GET, DELETE, OPTIONS',
    'Access-Control-Allow-Headers': 'Content-Type, Accept, Authorization, Mcp-Session-Id, Mcp-Protocol-Version, Last-Event-ID',
    'Access-Control-Expose-Headers': 'Mcp-Session-Id',
    'Access-Control-Max-Age': '86400',
  });
  if (req.method === 'OPTIONS') res.status(204).end();
  else next();
};

const errorHandler: ErrorRequestHandler = (err, req, res, next) => {
  if (res.headersSent) return next(err);
  const reply = (status: number, error: string, message: string) => {
    if (req.originalUrl.startsWith('/mcp'))
      res.status(status).json({ jsonrpc: '2.0', error: { code: -32600, message }, id: null });
    else res.status(status).json({ error, message });
  };

  if (err instanceof ServiceError) return reply(err.status, err.code, err.message);
  if (err instanceof z.ZodError)
    return reply(400, 'invalid_input', err.issues.map((i) => `${i.path.join('.') || 'body'}: ${i.message}`).join('; '));
  // body-parser errors
  if (err?.type === 'entity.too.large') return reply(413, 'too_large', 'Requête trop volumineuse.');
  if (err?.type === 'entity.parse.failed') return reply(400, 'invalid_json', 'JSON invalide.');

  console.error(err);
  reply(500, 'internal', 'Erreur interne du serveur.');
};
