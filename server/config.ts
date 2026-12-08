// Server configuration, read from environment variables only (secrets never live in the repo).

import { z } from 'zod';
import type { ModelEndpoint } from './llm.ts';
import { openRouterEndpoint } from './openrouter.ts';

const int = (fallback: number, min = 1) => z.coerce.number().int().min(min).default(fallback);

const EnvSchema = z.object({
  PORT: int(3000),
  HOST: z.string().default('0.0.0.0'),
  /** Public URL of the site, e.g. https://musee.example.org. Used in logs and docs only. */
  PUBLIC_URL: z.url().optional(),
  /** Number of reverse proxies in front of the server, to read the client IP from X-Forwarded-For. */
  TRUST_PROXY: int(0, 0),
  /** A visit with no open tab expires after this much inactivity. */
  VISIT_TTL_MINUTES: int(120),
  MAX_VISITS: int(5000),
  MAX_VISITS_PER_IP: int(20),
  MAX_STREAMS_PER_IP: int(10),
  MAX_STREAMS_PER_VISIT: int(5),
  /** Requests per minute and per IP. */
  RATE_LIMIT_SITE: int(600),
  RATE_LIMIT_API: int(300),
  RATE_LIMIT_MCP: int(120),
  /** New visits per minute and per IP. */
  RATE_LIMIT_NEW_VISITS: int(10),
  /** AI guide (spec § 5.3). Without a key the guide is disabled and its button hidden. */
  OPENROUTER_API_KEY: z.string().trim().min(1).optional(),
  OPENROUTER_MODEL: z.string().trim().min(1).default('qwen/qwen3.8-flash'),
  /** Longest answer of the guide, in tokens (each model call). */
  GUIDE_MAX_TOKENS: int(1000),
  /** Messages to the guide per minute, per IP and per visit. */
  RATE_LIMIT_GUIDE: int(10),
  RATE_LIMIT_GUIDE_VISIT: int(6),
  /** JSON file of the audience counters (a Docker volume in production). In memory when not set. */
  STATS_FILE: z.string().optional(),
  // Model endpoints (OpenAI-compatible) per role. GUIDE_* replace OPENROUTER_* for the guide when set.
  ...endpointVars('GUIDE'),
  ...endpointVars('EXPERT'),
  ...endpointVars('VERIFIER'),
  ...endpointVars('EMBEDDINGS'),
  /** Learning knowledge base (docs/voice.md). Off by default. */
  KNOWLEDGE_ENABLED: z.stringbool().default(false),
  /** JSON file of the knowledge base (a Docker volume). In memory when not set. */
  KNOWLEDGE_FILE: z.string().optional(),
  KNOWLEDGE_REVIEW_MONTHS: int(6),
  KNOWLEDGE_REJECTED_TTL_MONTHS: int(3),
  /** Voice guide (docs/voice.md). Off by default. */
  VOICE_ENABLED: z.stringbool().default(false),
  VOICE_TIER: z.enum(['light', 'boost']).default('light'),
  VOICE_STT_URL: z.url().optional(),
  VOICE_TTS_URL: z.url().optional(),
  VOICE_STT_MODEL: z.string().trim().min(1).optional(),
  VOICE_TTS_VOICE: z.string().trim().min(1).optional(),
  VOICE_TTS_MODEL: z.string().trim().min(1).optional(),
  KYUTAI_API_KEY: z.string().trim().min(1).optional(),
  VOICE_MAX_SESSION_MINUTES: int(15),
  VOICE_IDLE_SECONDS: int(120),
  /** Bearer token of the knowledge admin page. Without it the admin API is disabled. */
  ADMIN_TOKEN: z.string().trim().min(16).optional(),
});

function endpointVars<P extends string>(prefix: P) {
  return {
    [`${prefix}_BASE_URL`]: z.url().optional(),
    [`${prefix}_API_KEY`]: z.string().trim().min(1).optional(),
    [`${prefix}_MODEL`]: z.string().trim().min(1).optional(),
  } as Record<`${P}_BASE_URL` | `${P}_API_KEY` | `${P}_MODEL`, z.ZodOptional<z.ZodString>>;
}

export type Config = {
  port: number;
  host: string;
  publicUrl: string | undefined;
  trustProxy: number;
  visits: { ttlMs: number; maxVisits: number; maxVisitsPerIp: number; maxStreamsPerVisit: number };
  maxStreamsPerIp: number;
  rateLimits: { site: number; api: number; mcp: number; newVisits: number; guide: number; guideVisit: number };
  /** AI guide; `apiKey` undefined: disabled. */
  guide: { apiKey: string | undefined; model: string; maxTokens: number };
  /** Maximum size of a JSON request body. */
  bodyLimit: string;
  statsFile: string | undefined;
  /** Model endpoints per role; undefined: not configured. */
  models: { guide?: ModelEndpoint; expert?: ModelEndpoint; verifier?: ModelEndpoint; embeddings?: ModelEndpoint };
  knowledge: { enabled: boolean; file: string | undefined; reviewMonths: number; rejectedTtlMonths: number };
  voice: {
    enabled: boolean;
    tier: 'light' | 'boost';
    sttUrl?: string;
    ttsUrl?: string;
    sttModel?: string;
    ttsVoice?: string;
    ttsModel?: string;
    kyutaiApiKey?: string;
    maxSessionMs: number;
    idleMs: number;
  };
  adminToken: string | undefined;
};

type Env = z.output<typeof EnvSchema>;

function endpoint(e: Env, prefix: 'GUIDE' | 'EXPERT' | 'VERIFIER' | 'EMBEDDINGS'): ModelEndpoint | undefined {
  const baseUrl = e[`${prefix}_BASE_URL`];
  const model = e[`${prefix}_MODEL`];
  const apiKey = e[`${prefix}_API_KEY`];
  if (!baseUrl || !model) return undefined;
  return { baseUrl, ...(apiKey ? { apiKey } : {}), model };
}

/** Every variable missing for the features turned on, as "NAME: reason" lines. */
function missing(e: Env): string[] {
  const out: string[] = [];
  const need = (prefix: string, why: string) => {
    for (const suffix of ['BASE_URL', 'MODEL'])
      if (!e[`${prefix}_${suffix}` as keyof Env]) out.push(`  - ${prefix}_${suffix}: required by ${why}`);
  };
  const hasGuide = Boolean(e.OPENROUTER_API_KEY || (e.GUIDE_BASE_URL && e.GUIDE_MODEL));
  if (e.KNOWLEDGE_ENABLED) {
    if (!hasGuide) out.push('  - GUIDE_MODEL (or OPENROUTER_API_KEY): required by KNOWLEDGE_ENABLED');
    need('EXPERT', 'KNOWLEDGE_ENABLED');
    need('VERIFIER', 'KNOWLEDGE_ENABLED');
    need('EMBEDDINGS', 'KNOWLEDGE_ENABLED');
  }
  if (e.VOICE_ENABLED) {
    if (!hasGuide) out.push('  - GUIDE_MODEL (or OPENROUTER_API_KEY): required by VOICE_ENABLED');
    if (!e.VOICE_STT_URL) out.push('  - VOICE_STT_URL: required by VOICE_ENABLED');
    if (!e.VOICE_TTS_URL) out.push('  - VOICE_TTS_URL: required by VOICE_ENABLED');
    if (!e.VOICE_TTS_VOICE) out.push('  - VOICE_TTS_VOICE: required by VOICE_ENABLED');
  }
  if (e.GUIDE_BASE_URL && !e.GUIDE_MODEL) out.push('  - GUIDE_MODEL: required with GUIDE_BASE_URL');
  return out;
}

export function loadConfig(env: NodeJS.ProcessEnv = process.env): Config {
  // An empty variable (e.g. `PUBLIC_URL: ${PUBLIC_URL:-}` in compose.yaml) means "not set".
  const set = Object.fromEntries(Object.entries(env).filter(([, value]) => value !== ''));
  const parsed = EnvSchema.safeParse(set);
  if (!parsed.success) {
    const details = parsed.error.issues.map((i) => `  - ${i.path.join('.')}: ${i.message}`).join('\n');
    throw new Error(`Invalid environment variables:\n${details}`);
  }
  const e = parsed.data;
  const problems = missing(e);
  if (problems.length > 0) throw new Error(`Invalid environment variables:\n${problems.join('\n')}`);
  const guideEndpoint =
    endpoint(e, 'GUIDE') ?? (e.OPENROUTER_API_KEY ? openRouterEndpoint(e.OPENROUTER_API_KEY, e.OPENROUTER_MODEL, e.PUBLIC_URL) : undefined);
  return {
    port: e.PORT,
    host: e.HOST,
    publicUrl: e.PUBLIC_URL,
    trustProxy: e.TRUST_PROXY,
    visits: {
      ttlMs: e.VISIT_TTL_MINUTES * 60_000,
      maxVisits: e.MAX_VISITS,
      maxVisitsPerIp: e.MAX_VISITS_PER_IP,
      maxStreamsPerVisit: e.MAX_STREAMS_PER_VISIT,
    },
    maxStreamsPerIp: e.MAX_STREAMS_PER_IP,
    rateLimits: {
      site: e.RATE_LIMIT_SITE,
      api: e.RATE_LIMIT_API,
      mcp: e.RATE_LIMIT_MCP,
      newVisits: e.RATE_LIMIT_NEW_VISITS,
      guide: e.RATE_LIMIT_GUIDE,
      guideVisit: e.RATE_LIMIT_GUIDE_VISIT,
    },
    guide: { apiKey: e.OPENROUTER_API_KEY, model: e.OPENROUTER_MODEL, maxTokens: e.GUIDE_MAX_TOKENS },
    bodyLimit: '32kb',
    statsFile: e.STATS_FILE,
    models: { guide: guideEndpoint, expert: endpoint(e, 'EXPERT'), verifier: endpoint(e, 'VERIFIER'), embeddings: endpoint(e, 'EMBEDDINGS') },
    knowledge: {
      enabled: e.KNOWLEDGE_ENABLED,
      file: e.KNOWLEDGE_FILE,
      reviewMonths: e.KNOWLEDGE_REVIEW_MONTHS,
      rejectedTtlMonths: e.KNOWLEDGE_REJECTED_TTL_MONTHS,
    },
    voice: {
      enabled: e.VOICE_ENABLED,
      tier: e.VOICE_TIER,
      sttUrl: e.VOICE_STT_URL,
      ttsUrl: e.VOICE_TTS_URL,
      sttModel: e.VOICE_STT_MODEL,
      ttsVoice: e.VOICE_TTS_VOICE,
      ttsModel: e.VOICE_TTS_MODEL,
      kyutaiApiKey: e.KYUTAI_API_KEY,
      maxSessionMs: e.VOICE_MAX_SESSION_MINUTES * 60_000,
      idleMs: e.VOICE_IDLE_SECONDS * 1000,
    },
    adminToken: e.ADMIN_TOKEN,
  };
}
