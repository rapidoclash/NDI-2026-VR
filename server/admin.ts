// Admin API of the knowledge base (/api/admin/knowledge): the team reads the answers the expert found, then
// validates, edits or rejects them. Only validated answers are served by the guide. Protected by ADMIN_TOKEN.

import { timingSafeEqual } from 'node:crypto';
import { Router, type RequestHandler } from 'express';
import { z } from 'zod';
import { ServiceError } from './errors.ts';
import { verifyAnswer, type ExpertDeps } from './expert.ts';
import type { KnowledgeBase } from './knowledge/index.ts';

export type AdminOptions = {
  /** Getters, so that the base can be replaced (tests) without rebuilding the app. */
  kb: () => KnowledgeBase;
  expert: () => ExpertDeps;
  token: string;
};

const Reviewer = z.string().trim().min(1).max(60);
const ValidateBody = z.strictObject({
  reviewer: Reviewer,
  question: z.string().trim().min(1).max(1_000).optional(),
  answer: z.string().trim().min(1).max(4_000).optional(),
});
const RejectBody = z.strictObject({ reviewer: Reviewer, reason: z.string().trim().min(1).max(500) });
const StatusQuery = z.enum(['pending', 'validated', 'rejected']);
const RECHECK_TIMEOUT_MS = 45_000;

export function adminRouter(options: AdminOptions): Router {
  const router = Router();
  const expected = Buffer.from(options.token);

  const authorize: RequestHandler = (req, _res, next) => {
    const given = Buffer.from(/^Bearer (.+)$/.exec(req.get('authorization') ?? '')?.[1] ?? '');
    if (given.length !== expected.length || !timingSafeEqual(given, expected)) throw new ServiceError('unauthorized', 'Jeton invalide.');
    next();
  };

  const entry = (id: string) => {
    const found = options.kb().get(id);
    if (!found) throw new ServiceError('not_found', 'Réponse inconnue.');
    return found;
  };

  router.use('/admin', authorize);

  router.get('/admin/knowledge', (req, res) => {
    const status = StatusQuery.safeParse(req.query.status);
    if (!status.success) throw new ServiceError('invalid_input', 'status : pending, validated ou rejected.');
    res.json({ entries: options.kb().list(status.data) });
  });

  router.post('/admin/knowledge/:id/validate', async (req, res) => {
    const body = ValidateBody.parse(req.body ?? {});
    const current = entry(String(req.params.id));
    if (body.answer !== undefined && body.answer !== current.answer) {
      const tag = current.tags.exhibit;
      const check = await verifyAnswer(options.expert(), { answer: body.answer, sources: current.sources, exhibitId: tag ?? null }, AbortSignal.timeout(RECHECK_TIMEOUT_MS));
      if (!check.supported) throw new ServiceError('unsupported', 'Les sources ne soutiennent pas la réponse modifiée.');
    }
    const edits = { ...(body.question !== undefined ? { question: body.question } : {}), ...(body.answer !== undefined ? { answer: body.answer } : {}) };
    res.json({ entry: await options.kb().validate(current.id, body.reviewer, edits) });
  });

  router.post('/admin/knowledge/:id/reject', async (req, res) => {
    const body = RejectBody.parse(req.body ?? {});
    const current = entry(String(req.params.id));
    res.json({ entry: await options.kb().reject(current.id, body.reviewer, body.reason) });
  });

  return router;
}
