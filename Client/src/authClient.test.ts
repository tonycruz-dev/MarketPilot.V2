import { afterEach, describe, expect, it, vi } from 'vitest';
import { postPublicJson, sendAuthenticatedJson, startAuthenticatorSetup } from './api/client';

describe('cookie authentication client', () => {
  afterEach(() => vi.unstubAllGlobals());

  it('starts authenticator setup through the authenticated anti-forgery POST endpoint', async () => {
    const setupResponse = { sharedKey: 'test-only-placeholder', issuer: 'MarketPilot', account: 'admin@example.test' };
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(new Response(JSON.stringify({ requestToken: 'setup-csrf-token' }), { status: 200, headers: { 'Content-Type': 'application/json' } }))
      .mockResolvedValueOnce(new Response(JSON.stringify(setupResponse), { status: 200, headers: { 'Content-Type': 'application/json' } }));
    vi.stubGlobal('fetch', fetchMock);

    await expect(startAuthenticatorSetup()).resolves.toEqual(setupResponse);

    expect(fetchMock).toHaveBeenCalledTimes(2);
    expect(fetchMock.mock.calls[0][0]).toBe('/api/v2/auth/csrf');
    expect(fetchMock.mock.calls[1][0]).toBe('/api/v2/auth/2fa/setup');
    expect(fetchMock.mock.calls[1][1]).toMatchObject({ method: 'POST', credentials: 'include', body: '{}' });
    expect(new Headers(fetchMock.mock.calls[1][1]?.headers).get('Content-Type')).toBe('application/json');
    expect(new Headers(fetchMock.mock.calls[1][1]?.headers).get('X-CSRF-TOKEN')).toBe('setup-csrf-token');
  });

  it('fetches an anti-forgery token and submits credentials only to the same backend session', async () => {
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(new Response(JSON.stringify({ requestToken: 'csrf-request-token' }), { status: 200, headers: { 'Content-Type': 'application/json' } }))
      .mockResolvedValueOnce(new Response(JSON.stringify({ authenticated: true }), { status: 200, headers: { 'Content-Type': 'application/json' } }));
    vi.stubGlobal('fetch', fetchMock);

    await expect(postPublicJson('/api/v2/auth/login', { email: 'person@example.test', password: 'not-stored', rememberMe: true }))
      .resolves.toEqual({ authenticated: true });

    expect(fetchMock).toHaveBeenCalledTimes(2);
    expect(fetchMock.mock.calls[0][1]).toMatchObject({ credentials: 'include' });
    const submitted = fetchMock.mock.calls[1][1];
    expect(submitted).toMatchObject({ method: 'POST', credentials: 'include' });
    expect(new Headers(submitted?.headers).get('Content-Type')).toBe('application/json');
    expect(new Headers(submitted?.headers).get('X-CSRF-TOKEN')).toBe('csrf-request-token');
    expect(JSON.parse(String(fetchMock.mock.calls[1][1]?.body))).toEqual({ email: 'person@example.test', password: 'not-stored', rememberMe: true });
    expect(new Headers(submitted?.headers).has('Authorization')).toBe(false);
  });

  it('gets a new anti-forgery token across repeated sign-in and sign-out identity changes', async () => {
    const responses: Response[] = [];
    for (let cycle = 1; cycle <= 3; cycle++) {
      responses.push(
        new Response(JSON.stringify({ requestToken: `anonymous-${cycle}` }), { status: 200, headers: { 'Content-Type': 'application/json' } }),
        new Response(JSON.stringify({ authenticated: true }), { status: 200, headers: { 'Content-Type': 'application/json' } }),
        new Response(JSON.stringify({ requestToken: `authenticated-${cycle}` }), { status: 200, headers: { 'Content-Type': 'application/json' } }),
        new Response(null, { status: 204 }),
      );
    }
    const fetchMock = vi.fn().mockImplementation(() => Promise.resolve(responses.shift()!));
    vi.stubGlobal('fetch', fetchMock);

    for (let cycle = 1; cycle <= 3; cycle++) {
      await expect(postPublicJson('/api/v2/auth/login', { email: 'admin@example.test', password: 'not-stored', rememberMe: true }))
        .resolves.toEqual({ authenticated: true });
      await expect(sendAuthenticatedJson('/api/v2/auth/logout', 'POST')).resolves.toBeUndefined();
    }

    expect(fetchMock).toHaveBeenCalledTimes(12);
    const mutations = fetchMock.mock.calls.filter(([, init]) => init?.method === 'POST');
    expect(mutations.map(([, init]) => new Headers(init?.headers).get('X-CSRF-TOKEN'))).toEqual([
      'anonymous-1', 'authenticated-1', 'anonymous-2', 'authenticated-2', 'anonymous-3', 'authenticated-3',
    ]);
  });

  it('refreshes and retries once for an expired or invalid anti-forgery token', async () => {
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(new Response(JSON.stringify({ requestToken: 'stale-token' }), { status: 200, headers: { 'Content-Type': 'application/json' } }))
      .mockResolvedValueOnce(new Response(JSON.stringify({ title: 'A valid anti-forgery token is required.' }), { status: 400, headers: { 'Content-Type': 'application/problem+json' } }))
      .mockResolvedValueOnce(new Response(JSON.stringify({ requestToken: 'fresh-token' }), { status: 200, headers: { 'Content-Type': 'application/json' } }))
      .mockResolvedValueOnce(new Response(JSON.stringify({ authenticated: true }), { status: 200, headers: { 'Content-Type': 'application/json' } }));
    vi.stubGlobal('fetch', fetchMock);

    await expect(postPublicJson('/api/v2/auth/login', { email: 'admin@example.test', password: 'not-stored', rememberMe: false }))
      .resolves.toEqual({ authenticated: true });

    expect(fetchMock).toHaveBeenCalledTimes(4);
    expect(new Headers(fetchMock.mock.calls[1][1]?.headers).get('X-CSRF-TOKEN')).toBe('stale-token');
    expect(new Headers(fetchMock.mock.calls[3][1]?.headers).get('X-CSRF-TOKEN')).toBe('fresh-token');
  });
});
