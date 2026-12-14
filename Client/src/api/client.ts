export type HealthResponse = { status: 'Healthy' | 'Degraded' | 'Unhealthy' };
export type ProviderCollectionHealth = {
  provider: string; status: string | null; completedAtUtc: string | null; accountCount: number;
  positionCount: number; durationMilliseconds: number; warningCount: number; retryCount: number; safeSummary: string | null;
};
export type SnapshotCollectionHealth = {
  scheduledCollectionEnabled: boolean; schedulerOperating: boolean; nextScheduledAtUtc: string | null;
  lastAttemptedAtUtc: string | null; lastSuccessfulCollectionAtUtc: string | null; lastSchedulerOutcome: string | null;
  recentFailureCount: number; recentWarningCount: number; accountSnapshotCount: number; positionSnapshotCount: number;
  providers: ProviderCollectionHealth[];
};
export type ManualProviderCollection = {
  provider: string; status: string; currency: string; accountCount: number; positionCount: number;
  duplicateAccountsSkipped: number; duplicatePositionsSkipped: number; warningCount: number;
  retryCount: number; collectedAtUtc: string | null; durationMilliseconds: number; valuesReconciled: boolean | null; message: string;
};
export type ManualCollectionResponse = {
  startedAtUtc: string; completedAtUtc: string; durationMilliseconds: number;
  scheduledCollectionEnabled: boolean; providers: ManualProviderCollection[];
};

const configuredBaseUrl = import.meta.env.VITE_API_BASE_URL?.replace(/\/$/, '') ?? '';

export function apiUrl(path: string): string {
  return `${configuredBaseUrl}${path.startsWith('/') ? path : `/${path}`}`;
}

let historyToken = typeof sessionStorage === 'undefined' ? '' : sessionStorage.getItem('marketpilot.history-token') ?? '';

export function getHistoryToken(): string { return historyToken; }

export function setHistoryToken(token: string): void {
  historyToken = token.trim();
  if (typeof sessionStorage !== 'undefined') {
    if (historyToken) sessionStorage.setItem('marketpilot.history-token', historyToken);
    else sessionStorage.removeItem('marketpilot.history-token');
  }
}

export async function postPublicJson<T>(path: string, body: unknown): Promise<T> {
  const response = await fetchWithCsrf(path, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) });
  if (response.status === 401) throw new Error('The sign-in details could not be verified.');
  if (!response.ok) {
    const problem = await response.json().catch(() => null) as { message?: string; title?: string } | null;
    throw new Error(problem?.message ?? problem?.title ?? 'The request could not be completed.');
  }
  return response.status === 204 ? undefined as T : await response.json() as T;
}

export type WorkspaceIdentity = {
  authenticated: boolean; user?: { id?: string; email?: string | null }; roles?: string[];
  emailConfirmed?: boolean; twoFactorEnabled?: boolean; canAccessPrivatePortfolio?: boolean;
  canUseCopilot?: boolean; temporaryDevelopmentAccess?: boolean;
};

export async function sendAuthenticatedJson<T>(path: string, method: 'POST' | 'PATCH' | 'DELETE', body?: unknown): Promise<T> {
  const headers: Record<string, string> = {};
  if (body !== undefined) headers['Content-Type'] = 'application/json';
  if (historyToken) headers.Authorization = `Bearer ${historyToken}`;
  const request: RequestInit = { method, credentials: 'include', headers, ...(body === undefined ? {} : { body: JSON.stringify(body) }) };
  const response = await fetchWithCsrf(path, request);
  if (!response.ok) throw new Error(await safeRequestError(response));
  return response.status === 204 ? undefined as T : await response.json() as T;
}

export type AuthenticatorSetupResponse = { sharedKey: string; issuer: string; account: string };

export function startAuthenticatorSetup(): Promise<AuthenticatorSetupResponse> {
  return sendAuthenticatedJson<AuthenticatorSetupResponse>('/api/v2/auth/2fa/setup', 'POST', {});
}

export async function getHistoryJson<T>(path: string, signal?: AbortSignal): Promise<T> {
  const response = await fetch(apiUrl(path), {
    method: 'GET', credentials: 'include', signal,
    headers: historyToken ? { Authorization: `Bearer ${historyToken}` } : {},
  });
  if (response.status === 401) {
    window.dispatchEvent(new CustomEvent('marketpilot-auth-required'));
    throw new Error('Private history is locked. Enter the local API access token to continue.');
  }
  if (!response.ok) {
    const problem = await response.json().catch(() => null) as { title?: string; detail?: string; errors?: Record<string, string[]> } | null;
    const validation = problem?.errors ? Object.values(problem.errors).flat().join(' ') : '';
    throw new Error(validation || problem?.detail || problem?.title || `Historical API request failed (${response.status}).`);
  }
  return response.json() as Promise<T>;
}

export async function postHistoryJson<T>(path: string, signal?: AbortSignal): Promise<T> {
  const request: RequestInit = {
    method: 'POST', credentials: 'include', signal,
    headers: historyToken ? { Authorization: `Bearer ${historyToken}` } : {},
  };
  const response = await fetchWithCsrf(path, request);
  if (response.status === 401) {
    window.dispatchEvent(new CustomEvent('marketpilot-auth-required'));
    throw new Error('Private history is locked. Enter the local API access token to continue.');
  }
  if (!response.ok) throw new Error(await safeRequestError(response));
  return response.json() as Promise<T>;
}

export const getProviderJson = getHistoryJson;

export async function getHealth(signal?: AbortSignal): Promise<HealthResponse> {
  const response = await fetch(apiUrl('/health/ready'), { method: 'GET', credentials: 'include', signal });
  if (!response.ok) throw new Error(`Health request failed (${response.status}).`);
  return response.json() as Promise<HealthResponse>;
}

async function getCsrfToken(authorization?: string): Promise<string> {
  const headers = new Headers();
  if (authorization) headers.set('Authorization', authorization);
  const response = await fetch(apiUrl('/api/v2/auth/csrf'), { credentials: 'include', cache: 'no-store', headers });
  if (!response.ok) throw new Error('Could not establish a secure request.');
  const requestToken = (await response.json() as { requestToken?: string }).requestToken;
  if (!requestToken) throw new Error('Could not establish a secure request.');
  return requestToken;
}

export async function fetchWithCsrf(path: string, request: RequestInit): Promise<Response> {
  for (let attempt = 0; attempt < 2; attempt++) {
    const headers = new Headers(request.headers);
    headers.set('X-CSRF-TOKEN', await getCsrfToken(headers.get('Authorization') ?? undefined));
    const response = await fetch(apiUrl(path), { ...request, credentials: 'include', headers });
    if (attempt === 0 && await isAntiforgeryFailure(response)) continue;
    return response;
  }
  throw new Error('The secure request could not be completed.');
}

async function isAntiforgeryFailure(response: Response): Promise<boolean> {
  if (response.status !== 400) return false;
  const problem = await response.clone().json().catch(() => null) as { title?: string } | null;
  return problem?.title === 'A valid anti-forgery token is required.';
}

async function safeRequestError(response: Response): Promise<string> {
  const problem = await response.clone().json().catch(() => null) as { title?: string } | null;
  if (response.status === 400) {
    return problem?.title === 'A valid anti-forgery token is required.'
      ? 'The secure request could not be validated after refreshing its token. Please retry.'
      : 'The request could not be validated. Check the information and try again.';
  }
  if (response.status === 401) return 'Your sign-in session has expired. Sign in again to continue.';
  if (response.status === 403) return 'Your account does not have permission to perform this action.';
  if (response.status === 429) return 'Too many requests. Wait briefly and try again.';
  return `The request could not be completed (${response.status}).`;
}
