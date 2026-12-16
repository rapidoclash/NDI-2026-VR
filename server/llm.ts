// Model connectors in the OpenAI format (chat completions and embeddings), accepted by OpenRouter, NVIDIA,
// Gemini, Ollama, vLLM… Each role (guide, expert, verifier, embeddings) gets its own endpoint from the
// environment. Code only depends on the `ChatModel` and `Embedder` types, so tests can script the models.

export type ToolCall = { id: string; type: 'function'; function: { name: string; arguments: string } };

export type ChatMessage =
  | { role: 'system' | 'user'; content: string }
  | { role: 'assistant'; content: string | null; tool_calls?: ToolCall[] }
  | { role: 'tool'; tool_call_id: string; content: string };

export type ToolSpec = {
  type: 'function';
  function: { name: string; description: string; parameters: Record<string, unknown> };
};

export type ChatRequest = {
  messages: ChatMessage[];
  tools: ToolSpec[];
  /** `none`: the model must answer in text (last round). */
  toolChoice: 'auto' | 'none';
  maxTokens: number;
};

/** What a model call yields: pieces of text as they come, then the tool calls it asks for, if any. */
export type ChatEvent = { type: 'text'; text: string } | { type: 'tool_calls'; calls: ToolCall[] };

export type ChatModel = (request: ChatRequest, signal: AbortSignal) => AsyncIterable<ChatEvent>;

export type Embedder = { model: string; embed(texts: string[], signal?: AbortSignal): Promise<number[][]> };

/** An OpenAI-compatible endpoint: `baseUrl` ends before `/chat/completions` or `/embeddings`. */
export type ModelEndpoint = {
  baseUrl: string;
  apiKey?: string;
  model: string;
  /** Provider-specific fields added to the request body (e.g. OpenRouter's `provider`). */
  extraBody?: Record<string, unknown>;
  headers?: Record<string, string>;
};

export class ModelError extends Error {
  override name = 'ModelError';
}

/** Shape of a streamed chunk, as far as the code reads it. */
type Chunk = {
  error?: { message?: string };
  choices?: {
    delta?: {
      content?: string | null;
      tool_calls?: { index: number; id?: string; function?: { name?: string; arguments?: string } }[];
    };
  }[];
};

const endpointUrl = (baseUrl: string, path: string) => `${baseUrl.replace(/\/+$/, '')}/${path}`;

function headersOf(endpoint: ModelEndpoint): Record<string, string> {
  return {
    'Content-Type': 'application/json',
    ...(endpoint.apiKey ? { Authorization: `Bearer ${endpoint.apiKey}` } : {}),
    ...endpoint.headers,
  };
}

export function openAiChatModel(endpoint: ModelEndpoint, fetchImpl: typeof fetch = fetch): ChatModel {
  return async function* chat(request, signal) {
    const response = await fetchImpl(endpointUrl(endpoint.baseUrl, 'chat/completions'), {
      method: 'POST',
      signal,
      headers: headersOf(endpoint),
      body: JSON.stringify({
        model: endpoint.model,
        messages: request.messages,
        // Without tools, neither key: some providers refuse an empty array or tool_choice alone.
        ...(request.tools.length > 0 ? { tools: request.tools, tool_choice: request.toolChoice } : {}),
        max_tokens: request.maxTokens,
        temperature: 0.6,
        stream: true,
        ...endpoint.extraBody,
      }),
    });
    if (!response.ok || !response.body) {
      const detail = await response.text().catch(() => '');
      throw new ModelError(`${endpoint.baseUrl} answered ${response.status}: ${detail.slice(0, 300)}`);
    }

    // Tool calls arrive in pieces, keyed by their index.
    const calls: ToolCall[] = [];
    for await (const chunk of sseData(response.body)) {
      if (chunk.error) throw new ModelError(`stream error: ${chunk.error.message ?? 'unknown'}`);
      const delta = chunk.choices?.[0]?.delta;
      if (!delta) continue;
      if (delta.content) yield { type: 'text', text: delta.content };
      for (const part of delta.tool_calls ?? []) {
        const call = (calls[part.index] ??= { id: '', type: 'function', function: { name: '', arguments: '' } });
        if (part.id) call.id = part.id;
        if (part.function?.name) call.function.name += part.function.name;
        if (part.function?.arguments) call.function.arguments += part.function.arguments;
      }
    }
    const complete = calls.filter(Boolean).map((call, i) => ({ ...call, id: call.id || `call_${i}` }));
    if (complete.length > 0) yield { type: 'tool_calls', calls: complete };
  };
}

export function openAiEmbedder(endpoint: ModelEndpoint, fetchImpl: typeof fetch = fetch): Embedder {
  return {
    model: endpoint.model,
    async embed(texts, signal) {
      const response = await fetchImpl(endpointUrl(endpoint.baseUrl, 'embeddings'), {
        method: 'POST',
        signal,
        headers: headersOf(endpoint),
        body: JSON.stringify({ model: endpoint.model, input: texts }),
      });
      if (!response.ok) {
        const detail = await response.text().catch(() => '');
        throw new ModelError(`${endpoint.baseUrl} embeddings answered ${response.status}: ${detail.slice(0, 300)}`);
      }
      const { data } = (await response.json()) as { data: { index: number; embedding: number[] }[] };
      return [...data].sort((a, b) => a.index - b.index).map((d) => d.embedding);
    },
  };
}

/** One model call without tools; returns the whole text. */
export async function completeText(model: ChatModel, messages: ChatMessage[], maxTokens: number, signal: AbortSignal): Promise<string> {
  let text = '';
  for await (const event of model({ messages, tools: [], toolChoice: 'none', maxTokens }, signal)) {
    if (event.type === 'text') text += event.text;
  }
  return text;
}

/** Parses a Server-Sent Events body into the JSON of its `data:` lines, until `[DONE]`. Comments are skipped. */
export async function* sseData(body: ReadableStream<Uint8Array>): AsyncGenerator<Chunk> {
  const decoder = new TextDecoder();
  let buffer = '';
  for await (const bytes of body) {
    buffer += decoder.decode(bytes, { stream: true });
    let end: number;
    while ((end = buffer.indexOf('\n')) >= 0) {
      const line = buffer.slice(0, end).trimEnd();
      buffer = buffer.slice(end + 1);
      if (!line.startsWith('data:')) continue;
      const data = line.slice(5).trim();
      if (data === '[DONE]') return;
      try {
        yield JSON.parse(data) as Chunk;
      } catch {
        // A malformed line is skipped.
      }
    }
  }
}
