// Chat model behind the AI guide when it is served by OpenRouter: an OpenAI-compatible endpoint (server/llm.ts)
// with OpenRouter's app attribution headers and its data policy.

import { openAiChatModel, type ChatModel, type ModelEndpoint } from './llm.ts';

export type { ChatEvent, ChatMessage, ChatModel, ChatRequest, ToolCall, ToolSpec } from './llm.ts';
export { ModelError, sseData } from './llm.ts';

export type OpenRouterOptions = {
  apiKey: string;
  model: string;
  /** Public URL of the site, sent as HTTP-Referer (OpenRouter's app attribution). */
  referer?: string;
  fetch?: typeof fetch;
};

export const OPENROUTER_BASE_URL = 'https://openrouter.ai/api/v1';

/**
 * Visitors' messages must not be used for training: only providers that do not collect data may serve the guide.
 * OpenRouter fails the request if no such provider serves the model. Zero data retention (`zdr: true`) is not
 * required: the chosen model (qwen/qwen3.8-flash) has no such provider with tool calling.
 */
export const PROVIDER_POLICY = { data_collection: 'deny' } as const;

/** The endpoint of a model served by OpenRouter, with the data policy. */
export function openRouterEndpoint(apiKey: string, model: string, referer?: string): ModelEndpoint {
  return {
    baseUrl: OPENROUTER_BASE_URL,
    apiKey,
    model,
    extraBody: { provider: PROVIDER_POLICY },
    headers: { 'X-Title': "Musée des Réussites de l'Humanité", ...(referer ? { 'HTTP-Referer': referer } : {}) },
  };
}

export function openRouterModel({ apiKey, model, referer, fetch: fetchImpl = fetch }: OpenRouterOptions): ChatModel {
  return openAiChatModel(openRouterEndpoint(apiKey, model, referer), fetchImpl);
}
