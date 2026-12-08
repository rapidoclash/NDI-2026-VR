// Entry point: loads the configuration and the museum, then serves the site, the API and the MCP endpoint.
//   npm start            production (serves dist/, run `npm run build` first)
//   npm run dev:server   development, restarts on change (the site itself is served by `npm run dev`)

import { createApp } from './app.ts';
import { loadConfig } from './config.ts';
import type { ExpertDeps } from './expert.ts';
import { fetchSourceText } from './fetch-source.ts';
import { answer, BusyVisits, type GuideExtras } from './guide.ts';
import { knowledgeExtras } from './guide-knowledge.ts';
import { connectGuideTools } from './guide-tools.ts';
import { KnowledgeBase } from './knowledge/index.ts';
import { indexMuseum, museumGuard } from './knowledge-museum.ts';
import { openAiChatModel, openAiEmbedder } from './llm.ts';
import { loadMuseum } from './museum.ts';
import { StatsStore } from './stats.ts';
import { attachVoice } from './voice/endpoint.ts';
import { VoiceSession } from './voice/session.ts';
import { voiceEngines, voiceExtras } from './voice/setup.ts';
import { VisitStore } from './visits.ts';

const root = new URL('../', import.meta.url);
const config = loadConfig();
const museum = loadMuseum(root);
const visits = new VisitStore(config.visits);
const stats = new StatsStore({ file: config.statsFile });

const ctx = { museum, visits };

// Learning knowledge base (docs/voice.md): off by default.
const { models } = config;
let knowledge: { kb: KnowledgeBase; extras: GuideExtras; expert: ExpertDeps } | undefined;
if (config.knowledge.enabled && models.expert && models.verifier && models.embeddings) {
  const kb = await KnowledgeBase.open({
    file: config.knowledge.file,
    embedder: openAiEmbedder(models.embeddings),
    reviewMonths: config.knowledge.reviewMonths,
    rejectedTtlMonths: config.knowledge.rejectedTtlMonths,
    guard: museumGuard(museum),
  });
  await indexMuseum(kb, museum);
  await kb.sweep();
  setInterval(() => void kb.sweep().catch((e: unknown) => console.error('knowledge sweep:', e)), 24 * 3_600_000).unref();
  const expert: ExpertDeps = {
    museum,
    kb,
    expert: openAiChatModel(models.expert),
    verifier: openAiChatModel(models.verifier),
    models: { expert: models.expert.model, verifier: models.verifier.model },
    fetchSource: (url, signal) => fetchSourceText(url, { signal }),
  };
  knowledge = { kb, expert, extras: knowledgeExtras({ ctx, kb, expert }) };
}

// AI guide: enabled by an OpenRouter key (or GUIDE_*). It uses the museum's MCP tools, connected in process.
// One answer at a time per visit, shared by the chat and the voice guide.
const busy = new BusyVisits();
const { maxTokens } = config.guide;
const modelName = models.guide?.model;
const guide = models.guide
  ? {
      model: openAiChatModel(models.guide),
      tools: await connectGuideTools(ctx),
      maxTokens,
      rateLimits: { perIp: config.rateLimits.guide, perVisit: config.rateLimits.guideVisit },
      busy,
      ...(knowledge ? { extras: knowledge.extras } : {}),
    }
  : undefined;

const admin =
  knowledge && config.adminToken ? { kb: () => knowledge.kb, expert: () => knowledge.expert, token: config.adminToken } : undefined;
const app = createApp(ctx, { ...config, stats, siteDir: new URL('dist/', root), guide, admin });
const server = app.listen(config.port, config.host, () => {
  const { voice } = config;
  const url = config.publicUrl ?? `http://localhost:${config.port}`;
  console.log(`Museum server ready: ${url} (MCP: ${url}/mcp)`);
  console.log(`  ${museum.rooms.length} rooms, ${museum.nodes.length} positions, ${museum.items.length} exhibits`);
  console.log(guide ? `  AI guide: ${modelName}` : '  AI guide: disabled (no OPENROUTER_API_KEY)');
  console.log(knowledge ? `  Knowledge base: ${config.knowledge.file ?? 'in memory'} (expert ${models.expert?.model})` : '  Knowledge base: disabled');
  console.log(`  Statistics: ${config.statsFile ?? 'in memory (STATS_FILE not set)'}`);
  console.log(guide && voice.enabled ? `  Voice guide: ${voice.tier} (STT ${voice.sttUrl}, TTS ${voice.ttsUrl})` : '  Voice guide: disabled');
});

// Voice guide (docs/voice.md): off by default. Its turns are the guide's, with the voice prompt.
if (guide && config.voice.enabled) {
  const engines = voiceEngines(config.voice);
  const extras = voiceExtras(knowledge?.extras);
  attachVoice(server, {
    ctx,
    config: config.voice,
    makeSession: (visitCode, send) =>
      new VoiceSession(
        {
          tier: config.voice.tier,
          ...engines,
          busy,
          visitCode,
          runTurn: (history, emit, signal) =>
            answer({ ctx, model: guide.model, tools: guide.tools, visit: visits.get(visitCode), history, maxTokens, signal, emit, extras }),
        },
        send,
      ),
  });
}

const sweeper = setInterval(() => visits.sweep(), 60_000);
sweeper.unref();

function shutdown(signal: string): void {
  console.log(`${signal} received, closing`);
  clearInterval(sweeper);
  visits.closeAll();
  stats.flush();
  server.close(() => process.exit(0));
  setTimeout(() => process.exit(1), 5_000).unref();
}
process.on('SIGTERM', shutdown);
process.on('SIGINT', shutdown);
