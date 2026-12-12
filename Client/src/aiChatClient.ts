import { fetchWithCsrf } from './api/client';
import { getHistoryToken } from './api/client';

export type AiChatInput = { conversationId: string; message: string; modelId: string };
export type AiStreamEvent = {
  type: string;
  content?: string;
  conversationId?: string;
  modelId?: string;
  message?: string;
  sources?: Array<{ publisher: string; headline: string; url: string; publishedAtUtc: string | null; eventDate?: string | null; eventTimeZone?: string | null }>;
  inputTokens?: number;
  outputTokens?: number;
};

export async function streamAiChat(
  input: AiChatInput,
  onEvent: (event: AiStreamEvent) => void,
  signal: AbortSignal,
): Promise<void> {
  const headers = new Headers({ 'Content-Type': 'application/json', Accept: 'text/event-stream' });
  const token = getHistoryToken();
  if (token) headers.set('Authorization', `Bearer ${token}`);

  let response: Response;
  try {
    response = await fetchWithCsrf('/api/v2/ai/chat', {
      method: 'POST', credentials: 'include', signal, headers,
      body: JSON.stringify(input),
    });
  } catch (error) {
    if (signal.aborted || (error instanceof DOMException && error.name === 'AbortError')) throw error;
    throw new Error('MarketPilot AI could not be reached. Check the connection and try again.');
  }

  if (!response.ok) throw new Error(await safeHttpError(response));
  if (!response.body) throw new Error('MarketPilot AI returned no response stream. Try again.');

  const reader = response.body.getReader();
  const decoder = new TextDecoder();
  let buffer = '';
  let completed = false;
  const processFrame = (frame: string) => {
    for (const line of frame.split('\n')) {
      if (!line.startsWith('data: ')) continue;
      let event: AiStreamEvent;
      try { event = JSON.parse(line.slice(6)) as AiStreamEvent; }
      catch { throw new Error('MarketPilot AI returned an unreadable response. Try again.'); }
      if (event.type === 'error') throw new AiChatRequestError(safeStreamError(event.message));
      if (event.type === 'complete') completed = true;
      onEvent(event);
    }
  };

  try {
    while (true) {
      const { value, done } = await reader.read();
      if (done) break;
      buffer += decoder.decode(value, { stream: true });
      const frames = buffer.split('\n\n');
      buffer = frames.pop() ?? '';
      for (const frame of frames) processFrame(frame);
    }
    buffer += decoder.decode();
    if (buffer.trim()) processFrame(buffer);
  } catch (error) {
    if (signal.aborted || (error instanceof DOMException && error.name === 'AbortError')) throw error;
    if (error instanceof AiChatRequestError) throw error;
    throw new Error('The MarketPilot AI response was interrupted. Try again.');
  } finally {
    if (!completed && !signal.aborted) {
      try { await reader.cancel(); } catch { /* The stream may already be closed. */ }
    }
  }

  if (!completed && !signal.aborted) throw new Error('The MarketPilot AI response ended before completion. Try again.');
}

async function safeHttpError(response: Response): Promise<string> {
  const problem = await response.clone().json().catch(() => null) as { title?: string } | null;
  if (response.status === 400) {
    return problem?.title === 'A valid anti-forgery token is required.'
      ? 'Your secure request could not be validated after refreshing the token. Please retry.'
      : 'The AI request could not be validated. Check your question and try again.';
  }
  if (response.status === 401) return 'Your sign-in has expired. Sign in again to continue.';
  if (response.status === 403) return 'Your account does not have permission to use MarketPilot AI.';
  if (response.status === 429) return 'The MarketPilot AI request limit was reached. Try again later.';
  if (response.status === 503) return 'MarketPilot AI is temporarily unavailable. Try again shortly.';
  return 'MarketPilot AI could not complete the request. Try again shortly.';
}

function safeStreamError(message?: string): string {
  if (message === 'The Copilot request timed out.') return message;
  if (message === 'MarketPilot AI request limit reached. Try again later.') return message;
  if (message === 'MarketPilot Copilot authentication is not configured.') return message;
  if (message === 'The preferred GPT-6 Luna model is unavailable. Choose another model explicitly; no fallback model was selected.') return message;
  if (message === 'The requested Copilot model is unavailable. No fallback model was selected.') return message;
  if (message === 'Your active AI conversation limit has been reached. Start a new conversation.') return message;
  return 'MarketPilot AI could not complete the response. Check AI status and try again.';
}

class AiChatRequestError extends Error { }
