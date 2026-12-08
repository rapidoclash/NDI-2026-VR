// Knowledge base maintenance (docs/voice.md).
//   npm run knowledge:index   re-indexes the sheets of the real exhibits (run after the museum data changes)

import { loadConfig } from '../server/config.ts';
import { KnowledgeBase } from '../server/knowledge/index.ts';
import { indexMuseum, museumDocuments, museumGuard } from '../server/knowledge-museum.ts';
import { openAiEmbedder } from '../server/llm.ts';
import { loadMuseum } from '../server/museum.ts';

const command = process.argv[2];
if (command !== 'index') {
  console.error('Usage: npm run knowledge:index');
  process.exit(1);
}

const config = loadConfig();
if (!config.knowledge.enabled || !config.models.embeddings) {
  console.error('The knowledge base is disabled: set KNOWLEDGE_ENABLED=true and the EMBEDDINGS_* variables (see .env.example).');
  process.exit(1);
}

const museum = loadMuseum(new URL('../', import.meta.url));
const kb = await KnowledgeBase.open({
  file: config.knowledge.file,
  embedder: openAiEmbedder(config.models.embeddings),
  reviewMonths: config.knowledge.reviewMonths,
  rejectedTtlMonths: config.knowledge.rejectedTtlMonths,
  guard: museumGuard(museum),
});
await indexMuseum(kb, museum);
console.log(`Indexed ${museumDocuments(museum).length} real exhibits${config.knowledge.file ? ` in ${config.knowledge.file}` : ' (in memory: KNOWLEDGE_FILE not set)'}.`);
