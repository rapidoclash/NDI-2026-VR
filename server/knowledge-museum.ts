// Museum side of the knowledge base: indexes the sheets of real exhibits, and refuses what the museum imagines.
// The knowledge module itself (server/knowledge/) knows nothing of the museum.

import type { Item, Museum } from '../src/data/museum.ts';
import type { Guard, KnowledgeBase } from './knowledge/index.ts';

const DOCUMENT_PREFIX = 'exhibit:';

/** Text of an exhibit sheet, as given to the models and indexed. */
export function sheetText(museum: Museum, item: Item): string {
  const room = museum.locate(item.id)?.room.name;
  return `${item.title} (${item.year}), ${item.authors}. ${item.summary} ${item.anecdote}${room ? ` Salle : ${room}.` : ''}`;
}

/** The exhibit behind a `document` source id (`exhibit:<id>`), if any. */
export function documentItem(museum: Museum, documentId: string): Item | undefined {
  return documentId.startsWith(DOCUMENT_PREFIX) ? museum.getItem(documentId.slice(DOCUMENT_PREFIX.length)) : undefined;
}

export function museumDocuments(museum: Museum) {
  return museum.items
    .filter((item) => item.source === 'reel')
    .flatMap((item) => {
      const room = museum.locate(item.id)?.room;
      return room ? [{ id: `${DOCUMENT_PREFIX}${item.id}`, text: sheetText(museum, item), tags: { exhibit: item.id, room: room.id } }] : [];
    });
}

/**
 * What the museum imagines is never stored: an answer tied to a fiction exhibit must be about the real world today
 * (scope "present"), and a fiction sheet is never a source.
 */
export function museumGuard(museum: Museum): Guard {
  return (input) => {
    if (input.sources.length === 0) return 'no source';
    const exhibitId = input.tags.exhibit;
    if (exhibitId !== undefined) {
      const item = museum.getItem(exhibitId);
      if (!item) return `unknown exhibit ${exhibitId}`;
      if (item.source === 'fiction' && input.scope !== 'present') return 'fiction exhibit: only the present-day reality may be stored';
    }
    for (const source of input.sources) {
      if (source.kind !== 'document') continue;
      const item = documentItem(museum, source.id);
      if (!item) return `unknown document ${source.id}`;
      if (item.source !== 'reel') return 'a fiction sheet is not a source';
    }
    return null;
  };
}

export async function indexMuseum(kb: KnowledgeBase, museum: Museum): Promise<void> {
  await kb.indexDocuments('museum', museumDocuments(museum));
}
