import { afterEach, describe, expect, it, vi } from 'vitest';
import { streamAiChat } from './aiChatClient';

function eventStream(...events: unknown[]): Response {
  const body = events.map(event => `data: ${JSON.stringify(event)}\n\n`).join('');
  return new Response(body, { status: 200, headers: { 'Content-Type': 'text/event-stream' } });
}

describe('MarketPilot AI streaming client', () => {
  afterEach(() => vi.unstubAllGlobals());

  it('sends the cookie session, CSRF token, selected model and conversation context', async () => {
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(new Response(JSON.stringify({ requestToken: 'csrf-for-ai' }), { status: 200, headers: { 'Content-Type': 'application/json' } }))
      .mockResolvedValueOnce(eventStream(
        { type: 'started', conversationId: 'conversation-1', modelId: 'gpt-6-luna' },
        { type: 'delta', content: 'Research answer' },
        { type: 'complete', message: 'Completed' },
      ));
    vi.stubGlobal('fetch', fetchMock);
    const received: string[] = [];

    await streamAiChat({ conversationId: 'conversation-1', message: 'What changed?', modelId: 'gpt-6-luna' }, event => received.push(event.type), new AbortController().signal);

    expect(received).toEqual(['started', 'delta', 'complete']);
    expect(fetchMock).toHaveBeenCalledTimes(2);
    expect(fetchMock.mock.calls[0][0]).toContain('/api/v2/auth/csrf');
    expect(fetchMock.mock.calls[1][0]).toContain('/api/v2/ai/chat');
    const request = fetchMock.mock.calls[1][1];
    expect(request?.credentials).toBe('include');
    expect(new Headers(request?.headers).get('X-CSRF-TOKEN')).toBe('csrf-for-ai');
    expect(new Headers(request?.headers).get('Accept')).toBe('text/event-stream');
    expect(JSON.parse(String(request?.body))).toEqual({ conversationId: 'conversation-1', message: 'What changed?', modelId: 'gpt-6-luna' });
  });

  it('refreshes a rejected CSRF token and retries the AI stream once', async () => {
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(new Response(JSON.stringify({ requestToken: 'old-token' }), { status: 200 }))
      .mockResolvedValueOnce(new Response(JSON.stringify({ title: 'A valid anti-forgery token is required.' }), { status: 400, headers: { 'Content-Type': 'application/problem+json' } }))
      .mockResolvedValueOnce(new Response(JSON.stringify({ requestToken: 'new-token' }), { status: 200 }))
      .mockResolvedValueOnce(eventStream({ type: 'complete', message: 'Done' }));
    vi.stubGlobal('fetch', fetchMock);

    await streamAiChat({ conversationId: 'c1', message: 'A question', modelId: 'gpt-6-luna' }, () => undefined, new AbortController().signal);

    expect(fetchMock).toHaveBeenCalledTimes(4);
    expect(new Headers(fetchMock.mock.calls[1][1]?.headers).get('X-CSRF-TOKEN')).toBe('old-token');
    expect(new Headers(fetchMock.mock.calls[3][1]?.headers).get('X-CSRF-TOKEN')).toBe('new-token');
  });

  it('keeps the same conversation identifier across multiple streamed turns', async () => {
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(new Response(JSON.stringify({ requestToken: 'turn-1-csrf' }), { status: 200 }))
      .mockResolvedValueOnce(eventStream({ type: 'complete', conversationId: 'same-conversation' }))
      .mockResolvedValueOnce(new Response(JSON.stringify({ requestToken: 'turn-2-csrf' }), { status: 200 }))
      .mockResolvedValueOnce(eventStream({ type: 'complete', conversationId: 'same-conversation' }));
    vi.stubGlobal('fetch', fetchMock);
    const controller = new AbortController();

    await streamAiChat({ conversationId: 'same-conversation', message: 'First question', modelId: 'gpt-6-luna' }, () => undefined, controller.signal);
    await streamAiChat({ conversationId: 'same-conversation', message: 'Follow-up question', modelId: 'gpt-6-luna' }, () => undefined, controller.signal);

    expect(JSON.parse(String(fetchMock.mock.calls[1][1]?.body)).conversationId).toBe('same-conversation');
    expect(JSON.parse(String(fetchMock.mock.calls[3][1]?.body))).toMatchObject({ conversationId: 'same-conversation', message: 'Follow-up question' });
  });

  it('shows a useful sanitized HTTP error and does not retain an unfinished stream as success', async () => {
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(new Response(JSON.stringify({ requestToken: 'csrf-1' }), { status: 200 }))
      .mockResolvedValueOnce(new Response(JSON.stringify({ title: 'A valid anti-forgery token is required.', detail: 'Do not show this internal field.' }), { status: 400, headers: { 'Content-Type': 'application/problem+json' } }))
      .mockResolvedValueOnce(new Response(JSON.stringify({ requestToken: 'csrf-2' }), { status: 200 }))
      .mockResolvedValueOnce(new Response(JSON.stringify({ title: 'A valid anti-forgery token is required.', detail: 'Private exception detail.' }), { status: 400, headers: { 'Content-Type': 'application/problem+json' } }));
    vi.stubGlobal('fetch', fetchMock);

    await expect(streamAiChat({ conversationId: 'c1', message: 'A question', modelId: 'gpt-6-luna' }, () => undefined, new AbortController().signal))
      .rejects.toThrow('Your secure request could not be validated after refreshing the token. Please retry.');
    expect(fetchMock).toHaveBeenCalledTimes(4);
  });

  it('propagates request cancellation without exposing transport details', async () => {
    const controller = new AbortController();
    controller.abort();
    vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new DOMException('cancelled', 'AbortError')));
    await expect(streamAiChat({ conversationId: 'c1', message: 'A question', modelId: 'gpt-6-luna' }, () => undefined, controller.signal))
      .rejects.toMatchObject({ name: 'AbortError' });
  });
});
