// Admin page of the knowledge base (/admin): validate, edit then validate, reject or withdraw the answers the expert
// found. The token stays in this tab's sessionStorage only. Server side: server/admin.ts.

import './page.css';

type Source = { kind: 'url'; url: string } | { kind: 'document'; id: string };
type Entry = {
  id: string;
  question: string;
  answer: string;
  sources: Source[];
  quote: string;
  tags: Record<string, string>;
  scope: 'general' | 'present';
  asOf: string;
  reviewAt: string | null;
  status: 'pending' | 'validated' | 'rejected';
  reviewer: string | null;
  decidedAt: string | null;
  rejectReason: string | null;
};

const API = '/api/admin/knowledge';
const $ = <T extends Element>(selector: string) => document.querySelector<T>(selector)!;
const login = $<HTMLFormElement>('.admin__login');
const tabs = $<HTMLElement>('.admin__tabs');
const list = $<HTMLElement>('.admin__list');
const status = $<HTMLElement>('.admin__status');
let current: Entry['status'] = 'pending';

const auth = () => ({ token: sessionStorage.getItem('admin-token') ?? '', reviewer: sessionStorage.getItem('admin-reviewer') ?? '' });

async function api(path: string, init: RequestInit = {}): Promise<unknown> {
  const response = await fetch(`${API}${path}`, {
    ...init,
    headers: { 'Content-Type': 'application/json', Authorization: `Bearer ${auth().token}` },
  });
  const body = (await response.json().catch(() => ({}))) as { message?: string };
  if (!response.ok) throw new Error(body.message ?? `Erreur ${response.status}`);
  return body;
}

function el<K extends keyof HTMLElementTagNameMap>(tag: K, text?: string, attrs: Record<string, string> = {}): HTMLElementTagNameMap[K] {
  const node = document.createElement(tag);
  if (text !== undefined) node.textContent = text;
  for (const [name, value] of Object.entries(attrs)) node.setAttribute(name, value);
  return node;
}

function sourceNode(source: Source): HTMLElement {
  if (source.kind === 'document') return el('span', `fiche du musée ${source.id}`);
  const link = el('a', source.url, { href: source.url, target: '_blank', rel: 'noopener noreferrer' });
  return link;
}

function card(entry: Entry): HTMLElement {
  const box = el('article', undefined, { class: 'admin__card' });
  box.append(el('h2', entry.question));
  const answer = el('textarea', undefined, { 'aria-label': 'Réponse' });
  answer.value = entry.answer;
  answer.readOnly = true;
  box.append(answer);

  const details = el('dl');
  const row = (label: string, value: Node | string) => {
    const dd = el('dd');
    dd.append(value);
    details.append(el('dt', label), dd);
  };
  const sources = el('span');
  entry.sources.forEach((s, i) => sources.append(...(i ? [', '] : []), sourceNode(s)));
  row('Sources', sources);
  row('Citation', `« ${entry.quote} »`);
  row('Exposition', entry.tags.exhibit ?? '—');
  row('Portée', entry.scope === 'present' ? `réalité au ${entry.asOf}` : 'générale');
  if (entry.reviewAt) row('À revérifier le', entry.reviewAt);
  if (entry.reviewer) row('Décision', `${entry.reviewer}, ${entry.decidedAt?.slice(0, 10)}`);
  if (entry.rejectReason) row('Motif du refus', entry.rejectReason);
  box.append(details);

  const actions = el('div', undefined, { class: 'admin__actions' });
  const act = (label: string, run: () => Promise<void>) => {
    const button = el('button', label, { type: 'button' });
    button.addEventListener('click', () => {
      run()
        .then(load)
        .catch((error: Error) => (status.textContent = error.message));
    });
    actions.append(button);
  };
  const validate = (edits: { answer?: string } = {}) =>
    api(`/${entry.id}/validate`, { method: 'POST', body: JSON.stringify({ reviewer: auth().reviewer, ...edits }) }).then(() => undefined);
  const reject = async () => {
    const reason = prompt('Motif du refus ?');
    if (reason) await api(`/${entry.id}/reject`, { method: 'POST', body: JSON.stringify({ reviewer: auth().reviewer, reason }) });
  };

  if (entry.status === 'pending') {
    act('Valider', () => validate());
    const edit = el('button', 'Modifier puis valider', { type: 'button' });
    edit.addEventListener('click', () => {
      if (answer.readOnly) {
        answer.readOnly = false;
        answer.focus();
        edit.textContent = 'Valider la réponse modifiée';
      } else {
        validate({ answer: answer.value })
          .then(load)
          .catch((error: Error) => (status.textContent = error.message));
      }
    });
    actions.append(edit);
    act('Refuser', reject);
  } else if (entry.status === 'validated') {
    act('Retirer', reject);
  }
  box.append(actions);
  return box;
}

async function load(): Promise<void> {
  status.textContent = 'Chargement…';
  try {
    const { entries } = (await api(`?status=${current}`)) as { entries: Entry[] };
    list.replaceChildren(...entries.map(card));
    status.textContent = entries.length ? '' : 'Rien ici pour le moment.';
  } catch (error) {
    status.textContent = (error as Error).message;
  }
}

login.addEventListener('submit', (event) => {
  event.preventDefault();
  const data = new FormData(login);
  sessionStorage.setItem('admin-token', String(data.get('token')));
  sessionStorage.setItem('admin-reviewer', String(data.get('reviewer')).trim());
  start();
});

for (const button of tabs.querySelectorAll<HTMLButtonElement>('button')) {
  button.addEventListener('click', () => {
    current = button.dataset.status as Entry['status'];
    for (const b of tabs.querySelectorAll('button')) b.setAttribute('aria-pressed', String(b === button));
    void load();
  });
}

function start(): void {
  login.hidden = true;
  tabs.hidden = false;
  void load();
}

if (auth().token && auth().reviewer) start();
