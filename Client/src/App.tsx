import { createContext, lazy, Suspense, useContext, useEffect, useState } from 'react';
import { Link, Navigate, Route, Routes, useLocation, useNavigate } from 'react-router-dom';
import { getHealth, getHistoryJson, getHistoryToken, postHistoryJson, sendAuthenticatedJson, setHistoryToken, type ManualCollectionResponse, type SnapshotCollectionHealth, type WorkspaceIdentity } from './api/client';
import { requiresWorkspaceAuthentication } from './publicRoutePolicy';

const FinancialAnalyticsPages = lazy(() => import('./FinancialAnalyticsPages').then((module) => ({ default: module.FinancialAnalyticsPages })));
const SyntheticPerformanceChart = lazy(() => import('./SyntheticPerformanceChart'));
const MarketIntelligencePage = lazy(() => import('./MarketIntelligencePages').then(module => ({ default: module.MarketIntelligencePage })));
const MarketPilotAiPage = lazy(() => import('./MarketIntelligencePages').then(module => ({ default: module.MarketPilotAiPage })));
const AiSettingsPanel = lazy(() => import('./MarketIntelligencePages').then(module => ({ default: module.AiSettingsPanel })));
const PublicSite = lazy(() => import('./PublicSite').then(module => ({ default: module.PublicSite })));

type Page = 'overview' | 'indices' | 'crypto' | 'portfolio' | 'history' | 'market-intelligence' | 'ai' | 'health' | 'settings' | 'users' | 'synthetic';
const navigation: { id: Exclude<Page, 'synthetic'>; icon: string; label: string; group: string; path: string }[] = [
  { id: 'overview', icon: '▦', label: 'Overview', group: 'OVERVIEW', path: '/overview' },
  { id: 'indices', icon: '⌁', label: 'Global Indices', group: 'PROVIDERS', path: '/indices' },
  { id: 'crypto', icon: '₿', label: 'Cryptocurrency', group: 'PROVIDERS', path: '/cryptocurrency' },
  { id: 'market-intelligence', icon: '◈', label: 'Market Intelligence', group: 'INTELLIGENCE', path: '/market-intelligence' },
  { id: 'ai', icon: '✦', label: 'MarketPilot AI', group: 'INTELLIGENCE', path: '/ai' },
  { id: 'portfolio', icon: '⇄', label: 'Portfolio Analysis', group: 'ANALYSIS', path: '/portfolio' },
  { id: 'history', icon: '◷', label: 'Historical Performance', group: 'ANALYSIS', path: '/historical' },
  { id: 'health', icon: '◇', label: 'Data health', group: 'SYSTEM', path: '/health' },
  { id: 'settings', icon: '⚙', label: 'Settings', group: 'SYSTEM', path: '/settings' },
  { id: 'users', icon: '♙', label: 'User management', group: 'SYSTEM', path: '/users' },
];
const WorkspaceIdentityContext = createContext<{ ready: boolean; identity: WorkspaceIdentity | null }>({ ready: false, identity: null });
type DemoAccount = { id: string; name: string; symbol: string; color: string; allocated: number; base: number; drift: number; status: string };
const demoAccounts: DemoAccount[] = [
  { id: 'us30', name: 'Wall Street', symbol: 'US30 · USD', color: '#3976e8', allocated: 20000, base: 68400, drift: 4100, status: 'Preview' },
  { id: 'spx', name: 'Broad Market', symbol: 'SPX 500 · USD', color: '#149a82', allocated: 20000, base: 62900, drift: 2900, status: 'Preview' },
  { id: 'nas', name: 'Technology', symbol: 'NAS 100 · USD', color: '#825fcd', allocated: 20000, base: 74600, drift: -1800, status: 'Preview' },
  { id: 'btc', name: 'Bitcoin', symbol: 'BTCUSD · USD', color: '#d68a31', allocated: 20000, base: 59800, drift: 2200, status: 'Preview' },
];

export default function App() {
  const [identity, setIdentity] = useState<WorkspaceIdentity | null>(null);
  const [identityReady, setIdentityReady] = useState(false);
  useEffect(() => {
    let alive = true;
    const refresh = async () => {
      try { const value = await getHistoryJson<WorkspaceIdentity>('/api/v2/auth/me'); if (alive) { setIdentity(value); setIdentityReady(true); } }
      catch {
        if (import.meta.env.DEV && getHistoryToken()) {
          try { await getHistoryJson('/api/v2/analytics/metrics'); if (alive) { setIdentity({ authenticated: true, roles: ['Viewer'], canAccessPrivatePortfolio: true, canUseCopilot: false, temporaryDevelopmentAccess: true }); setIdentityReady(true); } return; }
          catch { /* old local token could not be verified */ }
        }
        if (alive) { setIdentity({ authenticated: false }); setIdentityReady(true); }
      }
    };
    const listener = () => { setIdentityReady(false); void refresh(); };
    void refresh(); window.addEventListener('marketpilot-auth-changed', listener);
    return () => { alive = false; window.removeEventListener('marketpilot-auth-changed', listener); };
  }, []);
  return <WorkspaceIdentityContext.Provider value={{ ready: identityReady, identity }}><Routes>
    <Route path="/" element={<PublicRoute page="home" />} />
    <Route path="/about" element={<PublicRoute page="about" />} />
    <Route path="/privacy" element={<PublicRoute page="privacy" />} />
    <Route path="/terms" element={<PublicRoute page="terms" />} />
    <Route path="/sign-in" element={<PublicRoute page="sign-in" />} />
    <Route path="/overview" element={<WorkspaceRoute><Shell page="overview" /></WorkspaceRoute>} />
    <Route path="/dashboard" element={<Navigate to="/overview" replace />} />
    <Route path="/indices" element={<WorkspaceRoute><Shell page="indices" /></WorkspaceRoute>} />
    <Route path="/oanda" element={<Navigate to="/indices" replace />} />
    <Route path="/cryptocurrency" element={<WorkspaceRoute><Shell page="crypto" /></WorkspaceRoute>} />
    <Route path="/crypto" element={<Navigate to="/cryptocurrency" replace />} />
    <Route path="/portfolio" element={<WorkspaceRoute><Shell page="portfolio" /></WorkspaceRoute>} />
    <Route path="/market-intelligence" element={<WorkspaceRoute><Shell page="market-intelligence" /></WorkspaceRoute>} />
    <Route path="/ai" element={<WorkspaceRoute><Shell page="ai" /></WorkspaceRoute>} />
    <Route path="/compare" element={<Navigate to="/portfolio" replace />} />
    <Route path="/historical" element={<WorkspaceRoute><Shell page="history" /></WorkspaceRoute>} />
    <Route path="/history" element={<Navigate to="/historical" replace />} />
    <Route path="/health" element={<WorkspaceRoute><Shell page="health" /></WorkspaceRoute>} />
    <Route path="/settings" element={<WorkspaceRoute><Shell page="settings" /></WorkspaceRoute>} />
    <Route path="/users" element={<WorkspaceRoute><Shell page="users" /></WorkspaceRoute>} />
    <Route path="/synthetic" element={<WorkspaceRoute><Shell page="synthetic" /></WorkspaceRoute>} />
    <Route path="*" element={<Navigate to="/" replace />} />
  </Routes></WorkspaceIdentityContext.Provider>;
}

function PublicRoute({ page }: { page: 'home' | 'about' | 'privacy' | 'terms' | 'sign-in' }) {
  return <Suspense fallback={<main className="public-loading" role="status">Loading MarketPilot…</main>}><PublicSite page={page} /></Suspense>;
}

function WorkspaceRoute({ children }: { children: React.ReactNode }) {
  const location = useLocation();
  const { ready, identity } = useContext(WorkspaceIdentityContext);
  if (!requiresWorkspaceAuthentication(location.pathname)) return children;
  if (!ready) return <main className="public-loading" role="status">Checking workspace access…</main>;
  if (identity?.authenticated) return children;
  const returnTo = `${location.pathname}${location.search}${location.hash}`;
  return <Navigate to={`/sign-in?returnTo=${encodeURIComponent(returnTo)}`} replace />;
}

function Shell({ page }: { page: Page }) {
  const navigate = useNavigate();
  const location = useLocation();
  const { identity } = useContext(WorkspaceIdentityContext);
  const [dark, setDark] = useState(() => localStorage.getItem('marketpilot.theme') === 'dark');
  const [menu, setMenu] = useState(false);
  const [tokenInput, setTokenInput] = useState('');
  const [authOpen, setAuthOpen] = useState(false);
  const [unlocked, setUnlocked] = useState(() => Boolean(getHistoryToken()));
  const [collectionHealth, setCollectionHealth] = useState<SnapshotCollectionHealth | null>(null);
  useEffect(() => { localStorage.setItem('marketpilot.theme', dark ? 'dark' : 'light'); }, [dark]);
  useEffect(() => { const open = () => setAuthOpen(true); window.addEventListener('marketpilot-auth-required', open); return () => window.removeEventListener('marketpilot-auth-required', open); }, []);
  useEffect(() => {
    const listener = (event: Event) => navigate('/' + (event as CustomEvent<Page>).detail);
    window.addEventListener('mpa-navigate', listener);
    return () => window.removeEventListener('mpa-navigate', listener);
  }, [navigate]);
  useEffect(() => {
    if (page === 'synthetic') return;
    const controller = new AbortController();
    getHistoryJson<SnapshotCollectionHealth>('/api/v2/snapshots/health', controller.signal)
      .then(setCollectionHealth).catch(() => setCollectionHealth(null));
    return () => controller.abort();
  }, [page]);

  const role = identity?.roles ?? [];
  const isAdmin = role.includes('Administrator');
  const canViewPortfolio = Boolean(identity?.canAccessPrivatePortfolio);
  const canAnalyzeMarkets = isAdmin || role.includes('Analyst');
  const visibleNavigation = navigation.filter(item => item.id === 'settings' || item.id === 'users' && isAdmin || item.id === 'health' && isAdmin || item.id === 'market-intelligence' && canAnalyzeMarkets || item.id === 'ai' && Boolean(identity?.canUseCopilot) && canAnalyzeMarkets || ['overview', 'indices', 'crypto', 'portfolio', 'history'].includes(item.id) && canViewPortfolio);
  const current = navigation.find((item) => item.path === location.pathname);
  const title = page === 'synthetic' ? 'Synthetic preview' : current?.label ?? 'Dashboard';
  const collectionLabel = page === 'synthetic' ? 'Synthetic preview'
    : collectionHealth?.scheduledCollectionEnabled
      ? collectionHealth.schedulerOperating ? 'Hourly collection active · Development' : 'Hourly collection enabled · not running'
      : collectionHealth ? 'Hourly collection disabled' : 'Checking collection status';
  const go = (path: string) => { navigate(path); setMenu(false); };

  return <div className={'app ' + (dark ? 'dark' : '')}>
    <aside className={'sidebar ' + (menu ? 'open' : '')}>
      <div className="brand"><div className="brand-mark">M</div><span>market<span className="brand-light">pilot</span><small>ANALYTICS</small></span><button className="collapse" onClick={() => setMenu(false)} aria-label="Close navigation">×</button></div>
      <div className="workspace"><span className="workspace-icon">M</span><span><b>MarketPilot V2</b><small>Private workspace</small></span><span className="chevron">⌄</span></div>
      <nav className="primary-nav" aria-label="Main navigation">{['OVERVIEW', 'PROVIDERS', 'INTELLIGENCE', 'ANALYSIS', 'SYSTEM'].map((group) => <div className="nav-group" key={group}>{visibleNavigation.some(item => item.group === group) && <div className="nav-label">{group}</div>}{visibleNavigation.filter((item) => item.group === group).map((item) => <Link key={item.id} className={'nav-item ' + (page === item.id ? 'active' : '')} aria-current={page === item.id ? 'page' : undefined} to={item.path} onClick={() => setMenu(false)}><span className="nav-icon">{item.icon}</span>{item.label}</Link>)}</div>)}</nav>
      <div className="sidebar-bottom"><i className={`sync-dot ${collectionHealth?.schedulerOperating ? 'is-live' : collectionHealth ? 'is-idle' : 'is-checking'}`}/><span><b>V2 · private workspace</b><small>{collectionHealth?.schedulerOperating ? 'Hourly collection · Development' : collectionHealth?.scheduledCollectionEnabled ? 'Hourly collection enabled · not running' : 'Checking collection · Development'}</small></span></div>
      <div className="profile"><div className="avatar">MP</div><span><b>{identity?.user?.email ?? 'Private workspace'}</b><small>{role.join(' · ') || 'Workspace user'}</small></span></div>
    </aside>
    {menu && <button className="scrim" aria-label="Close navigation overlay" onClick={() => setMenu(false)} />}
    <main className="main">
      <header className="topbar"><button className="mobile-menu" aria-label="Open navigation" onClick={() => setMenu(true)}>☰</button><div className="crumb">Workspace <span>/</span><b>{title}</b></div><div className="top-actions">{page === 'synthetic' && <button className="preview-switch" onClick={() => go('/overview')}>Return to overview</button>}{identity?.temporaryDevelopmentAccess && <button className="history-unlock" onClick={() => { if (unlocked) { setHistoryToken(''); setUnlocked(false); window.dispatchEvent(new Event('marketpilot-auth-changed')); } else setAuthOpen(value => !value); }}>{unlocked ? 'Temporary access · Lock' : 'Unlock history'}</button>}{!identity?.temporaryDevelopmentAccess && <button className="history-unlock" onClick={async () => { await sendAuthenticatedJson('/api/v2/auth/logout', 'POST'); window.dispatchEvent(new Event('marketpilot-auth-changed')); navigate('/sign-in', { replace: true }); }}>Sign out</button>}<button className="icon-button" aria-label="Toggle light or dark theme" onClick={() => setDark((value) => !value)}>{dark ? '☼' : '◐'}</button></div>
        {authOpen && <form className="auth-popover" onSubmit={event => { event.preventDefault(); setHistoryToken(tokenInput); setUnlocked(Boolean(tokenInput.trim())); setAuthOpen(false); setTokenInput(''); if (tokenInput.trim()) window.location.reload(); }}><label htmlFor="history-token">Local API access token</label><input id="history-token" type="password" autoComplete="off" value={tokenInput} onChange={event => setTokenInput(event.target.value)} placeholder="Paste the local development token" /><small>Used only in this browser session. It is sent to the local API in an Authorization header.</small><div><button type="submit">Unlock private history</button><button type="button" onClick={() => setAuthOpen(false)}>Cancel</button></div></form>}
      </header>
      <div className={page === 'ai' ? 'content content-ai' : 'content'}>
        {page !== 'ai' && <div className="welcome"><div><div className="eyebrow">{page === 'synthetic' ? 'SYNTHETIC PREVIEW · USD EXAMPLES' : page === 'history' ? 'AUTHENTICATED · LOCAL HISTORICAL DATA' : 'MARKET PILOT · FINANCIAL ANALYTICS'}</div><h1>{title}</h1><p>{description(page)}</p></div><div className="top-context"><span className={`sync-dot ${collectionHealth?.schedulerOperating ? 'is-live' : collectionHealth ? 'is-idle' : 'is-checking'}`}/><span><small>COLLECTION STATUS</small><b>{collectionLabel}</b></span></div></div>}
        <Suspense fallback={<section className="panel page-loading">Loading page…</section>}>
          {page === 'synthetic' ? <SyntheticPreview dark={dark} />
            : page === 'users' ? <UserManagementPage />
            : page === 'history' ? <FinancialAnalyticsPages page="history" dark={dark} />
              : page === 'market-intelligence' ? <MarketIntelligencePage />
                : page === 'ai' ? <MarketPilotAiPage />
              : page === 'health' ? <HealthPage />
                  : page === 'settings' ? <><Settings dark={dark} onToggle={() => setDark((value) => !value)} /><AccountSecurityPanel identity={identity} /><AiSettingsPanel /></>
                  : <FinancialAnalyticsPages page={page === 'overview' || page === 'indices' || page === 'crypto' || page === 'portfolio' ? page : 'overview'} dark={dark} />}
        </Suspense>
        {page !== 'ai' && <footer><span>MarketPilot V2 · Financial analytics</span><span>{page === 'synthetic' ? 'Illustrative synthetic values · separate from actual database history.' : collectionHealth?.scheduledCollectionEnabled ? 'Development-only hourly snapshots · currencies and source metrics remain separate.' : 'Historical values are queried through authenticated APIs; no combined GBP/USD totals are calculated.'}</span></footer>}
      </div>
    </main>
  </div>;
}

function description(page: Page) {
  const copy: Record<Page, string> = {
    overview: 'Live broker responses and persisted V2 snapshots, with GBP and USD kept separate.',
    indices: 'Eight OANDA Practice accounts, persisted financial metrics, and two clearly separated historical datasets.',
    crypto: 'Crypto Demo positions, USD allocation, reconciliation, and separate V2 and legacy histories.',
    'market-intelligence': 'Read-only OANDA CFD and Alpaca crypto market prices with timestamps and daily OHLC context.',
    ai: 'On-demand financial research using official public news and economic calendars, with provider data kept separate from AI.',
    portfolio: 'Compare provider portfolios, observed changes, allocation and eligible drawdown without calling them verified returns.',
    history: 'Explore actual legacy unrealised P/L and V2 broker snapshot history as distinct datasets.',
    health: 'Application readiness and historical data access status.',
    settings: 'Private workspace preferences and local data access.',
    users: 'Administrator controls for authorized accounts, roles, permissions, invitations and sessions.',
    synthetic: 'Illustrative chart values only; they are not actual trading results.',
  };
  return copy[page];
}

type ManagedUser = { id: string; email: string; isEnabled: boolean; emailConfirmed: boolean; twoFactorEnabled: boolean; canAccessPrivatePortfolio: boolean; canUseCopilot: boolean; createdAtUtc: string; roles: string[] };
function AccountSecurityPanel({ identity }: { identity: WorkspaceIdentity | null }) {
  const [currentPassword, setCurrentPassword] = useState('');
  const [newPassword, setNewPassword] = useState('');
  const [code, setCode] = useState('');
  const [sharedKey, setSharedKey] = useState('');
  const [recoveryCodes, setRecoveryCodes] = useState<string[]>([]);
  const [twoFactorEnabled, setTwoFactorEnabled] = useState(Boolean(identity?.twoFactorEnabled));
  const [busy, setBusy] = useState(false);
  const [notice, setNotice] = useState('');
  const [error, setError] = useState('');
  if (identity?.temporaryDevelopmentAccess) return <section className="panel account-security-panel"><h2>Account security</h2><p>Manage your password and authenticator after permanent sign-in is available. The temporary local Development token has no account password or administrator privileges.</p></section>;
  const startSetup = async () => {
    setBusy(true); setError(''); setNotice('');
    try { const result = await getHistoryJson<{ sharedKey: string }>('/api/v2/auth/2fa/setup'); setSharedKey(result.sharedKey); }
    catch (caught) { setError(caught instanceof Error ? caught.message : 'Authenticator setup could not start.'); }
    finally { setBusy(false); }
  };
  const enable = async (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault(); setBusy(true); setError(''); setNotice('');
    try { const result = await sendAuthenticatedJson<{ recoveryCodes: string[] }>('/api/v2/auth/2fa/enable', 'POST', { code }); setRecoveryCodes(result.recoveryCodes); setTwoFactorEnabled(true); setSharedKey(''); setCode(''); setNotice('Two-factor authentication is enabled. Store each recovery code securely; they are shown once.'); }
    catch (caught) { setError(caught instanceof Error ? caught.message : 'The authenticator code could not be verified.'); }
    finally { setBusy(false); }
  };
  const disable = async (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault(); setBusy(true); setError(''); setNotice('');
    try { await sendAuthenticatedJson('/api/v2/auth/2fa/disable', 'POST', { code }); setTwoFactorEnabled(false); setRecoveryCodes([]); setCode(''); setNotice('Two-factor authentication has been disabled.'); }
    catch (caught) { setError(caught instanceof Error ? caught.message : 'The authenticator code could not be verified.'); }
    finally { setBusy(false); }
  };
  const changePassword = async (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault(); setBusy(true); setError(''); setNotice('');
    try { await sendAuthenticatedJson('/api/v2/auth/change-password', 'POST', { currentPassword, newPassword }); setCurrentPassword(''); setNewPassword(''); setNotice('Password changed. Other existing sessions have been invalidated.'); }
    catch (caught) { setError(caught instanceof Error ? caught.message : 'Password could not be changed.'); }
    finally { setBusy(false); }
  };
  const copyRecoveryCodes = async () => { try { await navigator.clipboard.writeText(recoveryCodes.join('\n')); setNotice('Recovery codes copied. Store them in a secure password manager.'); } catch { setError('Clipboard access is unavailable; copy the displayed codes manually.'); } };
  return <section className="panel account-security-panel"><div className="eyebrow">ACCOUNT SECURITY</div><h2>Sign-in and two-factor security</h2><p>{identity?.user?.email ?? 'Signed-in account'} · email {identity?.emailConfirmed ? 'confirmed' : 'not confirmed'}</p>
    <div className="account-two-factor account-two-factor-prominent" id="two-factor"><div><h3>Two-factor authentication</h3><p>{twoFactorEnabled ? 'Authenticator app enabled' : 'Authenticator app not enabled'}{!twoFactorEnabled && ' · required for administrators before production use'}</p></div>{!twoFactorEnabled && !sharedKey && <button onClick={() => void startSetup()} disabled={busy}>Set up authenticator</button>}{twoFactorEnabled && <span className="user-status is-enabled">Enabled</span>}</div>
    <form className="account-security-form" onSubmit={changePassword}><h3>Change password</h3><label>Current password<input type="password" autoComplete="current-password" value={currentPassword} onChange={event => setCurrentPassword(event.target.value)} required/></label><label>New password<input type="password" autoComplete="new-password" value={newPassword} onChange={event => setNewPassword(event.target.value)} required/><small>Use at least 14 characters with upper and lower case letters, a number and a symbol.</small></label><button type="submit" disabled={busy}>{busy ? 'Saving…' : 'Change password'}</button></form>
    {sharedKey && <div className="account-two-factor"><h3>Finish authenticator setup</h3><p>Add the setup key to your authenticator app, then verify a current code.</p><form className="account-security-form" onSubmit={enable}><label>Authenticator setup key<code>{sharedKey}</code></label><label>Authenticator code<input inputMode="numeric" autoComplete="one-time-code" value={code} onChange={event => setCode(event.target.value)} required/></label><button type="submit" disabled={busy}>{busy ? 'Verifying…' : 'Verify and enable'}</button></form></div>}{twoFactorEnabled && <div className="account-two-factor"><form className="account-security-form" onSubmit={disable}><h3>Disable two-factor authentication</h3><label>Authenticator code<input inputMode="numeric" autoComplete="one-time-code" value={code} onChange={event => setCode(event.target.value)} required/></label><button type="submit" disabled={busy}>Disable two-factor</button></form></div>}{recoveryCodes.length > 0 && <div className="recovery-code-panel"><b>Recovery codes · shown once</b><code>{recoveryCodes.join('\n')}</code><button onClick={() => void copyRecoveryCodes()}>Copy recovery codes</button></div>}
    {error && <p className="manual-collection-error" role="alert">{error}</p>}{notice && <p role="status">{notice}</p>}
  </section>;
}

function UserManagementPage() {
  const { identity } = useContext(WorkspaceIdentityContext);
  const [users, setUsers] = useState<ManagedUser[]>([]);
  const [email, setEmail] = useState('');
  const [role, setRole] = useState('Viewer');
  const [portfolio, setPortfolio] = useState(false);
  const [copilot, setCopilot] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [message, setMessage] = useState('');
  const [confirmation, setConfirmation] = useState<{ user: ManagedUser; label: string; changes?: Partial<ManagedUser>; action?: 'invite' | 'revoke-sessions' } | null>(null);
  const [confirmBusy, setConfirmBusy] = useState(false);
  const load = async () => setUsers(await getHistoryJson<ManagedUser[]>('/api/v2/auth/users/'));
  useEffect(() => { if (identity?.roles?.includes('Administrator')) void load().catch(() => setError('User list could not be loaded.')); }, [identity]);
  if (!identity?.roles?.includes('Administrator')) return <section className="panel"><h2>Administrator access required</h2><p>This area is restricted to authorized administrators.</p></section>;
  const create = async (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault(); setBusy(true); setError(''); setMessage('');
    try { await sendAuthenticatedJson('/api/v2/auth/users/', 'POST', { email, roles: [role], canAccessPrivatePortfolio: portfolio, canUseCopilot: copilot }); setEmail(''); setMessage('Account created. Invitation status depends on configured email delivery.'); await load(); }
    catch (caught) { setError(caught instanceof Error ? caught.message : 'User could not be created.'); } finally { setBusy(false); }
  };
  const update = async (user: ManagedUser, changes: Partial<ManagedUser>) => {
    setError(''); setMessage('');
    try { await sendAuthenticatedJson(`/api/v2/auth/users/${encodeURIComponent(user.id)}`, 'PATCH', { isEnabled: changes.isEnabled ?? user.isEnabled, roles: changes.roles ?? user.roles, canAccessPrivatePortfolio: changes.canAccessPrivatePortfolio ?? user.canAccessPrivatePortfolio, canUseCopilot: changes.canUseCopilot ?? user.canUseCopilot }); setMessage('Account permissions updated.'); await load(); }
    catch (caught) { setError(caught instanceof Error ? caught.message : 'User could not be updated.'); }
  };
  const invoke = async (user: ManagedUser, action: 'invite' | 'revoke-sessions') => {
    setError(''); setMessage('');
    try { await sendAuthenticatedJson(`/api/v2/auth/users/${encodeURIComponent(user.id)}/${action}`, 'POST'); setMessage(action === 'invite' ? 'Invitation request processed.' : 'Existing sessions have been revoked.'); await load(); }
    catch (caught) { setError(caught instanceof Error ? caught.message : 'The request could not be completed.'); }
  };
  const confirm = async () => { if (!confirmation) return; setConfirmBusy(true); try { if (confirmation.changes) await update(confirmation.user, confirmation.changes); else if (confirmation.action) await invoke(confirmation.user, confirmation.action); setConfirmation(null); } finally { setConfirmBusy(false); } };
  return <div className="user-admin-page"><section className="panel user-invite-panel"><div className="user-admin-section-head"><div><div className="eyebrow">ADMINISTRATION</div><h2>Invite a user</h2><p>Create an authorized account. Access is denied unless each permission is explicitly granted.</p></div></div><form onSubmit={create} className="user-create-form"><label className="user-field">Email address<input type="email" value={email} onChange={event => setEmail(event.target.value)} autoComplete="off" placeholder="name@example.com" required/></label><label className="user-field">Role<select value={role} onChange={event => setRole(event.target.value)}><option>Viewer</option><option>Analyst</option><option>Administrator</option></select></label><fieldset className="user-permission-fieldset"><legend>Optional access</legend><label><input type="checkbox" checked={portfolio} onChange={event => setPortfolio(event.target.checked)}/> Private portfolio</label><label><input type="checkbox" checked={copilot} onChange={event => setCopilot(event.target.checked)}/> MarketPilot AI</label></fieldset><button className="user-primary-action" type="submit" disabled={busy}>{busy ? 'Creating…' : 'Create authorized user'}</button></form>{error && <p className="manual-collection-error" role="alert">{error}</p>}{message && <p role="status">{message}</p>}</section><section className="panel user-accounts-panel"><div className="user-admin-section-head"><div><div className="eyebrow">ACCESS CONTROL</div><h2>Existing accounts <span className="user-count">{users.length}</span></h2><p>Role and permission changes require confirmation.</p></div></div><div className="user-admin-list">{users.map(user => <article key={user.id} className="user-admin-row"><div className="user-admin-title"><div><b>{user.email}</b><span className={`user-status ${user.isEnabled ? 'is-enabled' : 'is-disabled'}`}>{user.isEnabled ? 'Enabled' : 'Disabled'}</span></div><span className="user-role-line">{user.roles.join(', ') || 'No role assigned'}</span></div><div className="user-admin-meta"><span><small>Email confirmation</small><b>{user.emailConfirmed ? 'Confirmed' : 'Unconfirmed'}</b></span><span><small>Two-factor authentication</small><b>{user.twoFactorEnabled ? 'Enabled' : 'Not enabled'}</b></span><span><small>Private portfolio</small><b>{user.canAccessPrivatePortfolio ? 'Allowed' : 'Not allowed'}</b></span><span><small>MarketPilot AI</small><b>{user.canUseCopilot ? 'Allowed' : 'Not allowed'}</b></span></div><div className="user-admin-actions"><label className="user-field">Role<select aria-label={`Role for ${user.email}`} value={user.roles[0] ?? 'Viewer'} onChange={event => setConfirmation({ user, changes: { roles: [event.target.value] }, label: `Change ${user.email}'s role to ${event.target.value}?` })}><option>Viewer</option><option>Analyst</option><option>Administrator</option></select></label><button onClick={() => setConfirmation({ user, changes: { canAccessPrivatePortfolio: !user.canAccessPrivatePortfolio }, label: `${user.canAccessPrivatePortfolio ? 'Remove' : 'Grant'} private portfolio access for ${user.email}?` })}>{user.canAccessPrivatePortfolio ? 'Remove portfolio access' : 'Grant portfolio access'}</button><button onClick={() => setConfirmation({ user, changes: { canUseCopilot: !user.canUseCopilot }, label: `${user.canUseCopilot ? 'Remove' : 'Grant'} MarketPilot AI access for ${user.email}?` })}>{user.canUseCopilot ? 'Remove AI access' : 'Grant AI access'}</button><button className={user.isEnabled ? 'user-danger-action' : ''} onClick={() => setConfirmation({ user, changes: { isEnabled: !user.isEnabled }, label: `${user.isEnabled ? 'Disable' : 'Enable'} ${user.email}'s account?` })}>{user.isEnabled ? 'Disable account' : 'Enable account'}</button><button onClick={() => setConfirmation({ user, action: 'invite', label: `Send or reset the invitation for ${user.email}?` })}>Send invitation / reset</button><button onClick={() => setConfirmation({ user, action: 'revoke-sessions', label: `Revoke all active sessions for ${user.email}? They will need to sign in again.` })}>Revoke sessions</button></div></article>)}</div></section>{confirmation && <div className="user-confirm-backdrop" onMouseDown={event => { if (event.target === event.currentTarget && !confirmBusy) setConfirmation(null); }}><section className="user-confirm-dialog" role="dialog" aria-modal="true" aria-labelledby="user-confirm-title"><h2 id="user-confirm-title">Confirm account change</h2><p>{confirmation.label}</p><p className="user-confirm-note">The current server-side administrator policy remains in force.</p><div><button disabled={confirmBusy} onClick={() => setConfirmation(null)}>Cancel</button><button className="user-primary-action" disabled={confirmBusy} onClick={() => void confirm()}>{confirmBusy ? 'Applying…' : 'Confirm'}</button></div></section></div>}</div>;
}

function SyntheticPreview({ dark }: { dark: boolean }) {
  return <><div className="synthetic-notice"><b>Synthetic demonstration data.</b> Figures below are illustrative examples and are not actual trading results.</div><section className="panel performance-panel"><div className="panel-heading"><div><div className="eyebrow">SYNTHETIC PREVIEW</div><h2>Illustrative asset values</h2><p>Generated demo series, separate from all actual financial records.</p></div></div><Suspense fallback={<div className="chart-host"/>}><SyntheticPerformanceChart chosen={demoAccounts} range="1M" dark={dark}/></Suspense></section></>;
}

function HealthPage() {
  const [status, setStatus] = useState<'checking' | 'healthy' | 'unavailable'>('checking');
  const [health, setHealth] = useState<SnapshotCollectionHealth | null>(null);
  const [lastResult, setLastResult] = useState<ManualCollectionResponse | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const refresh = async () => {
    const [apiHealth, snapshotHealth] = await Promise.all([
      getHealth(), getHistoryJson<SnapshotCollectionHealth>('/api/v2/snapshots/health'),
    ]);
    setStatus(apiHealth.status === 'Healthy' ? 'healthy' : 'unavailable');
    setHealth(snapshotHealth);
  };
  useEffect(() => { let live = true; Promise.all([getHealth(), getHistoryJson<SnapshotCollectionHealth>('/api/v2/snapshots/health')]).then(([apiHealth, snapshotHealth]) => { if (live) { setStatus(apiHealth.status === 'Healthy' ? 'healthy' : 'unavailable'); setHealth(snapshotHealth); } }).catch(() => { if (live) setStatus('unavailable'); }); return () => { live = false; }; }, []);
  const collect = async () => {
    setBusy(true); setError('');
    try {
      const result = await postHistoryJson<ManualCollectionResponse>('/api/v2/snapshots/collect');
      setLastResult(result);
      await refresh();
    } catch (caught) { setError(caught instanceof Error ? caught.message : 'Manual collection could not be completed.'); }
    finally { setBusy(false); }
  };
  const results = lastResult?.providers ?? [];
  return <>
    <div className="health-overview"><article className="panel health-state"><span className="health-status-icon">{status === 'healthy' ? '✓' : '…'}</span><div><div className="eyebrow">API LIVENESS</div><h2>{status === 'healthy' ? 'Application healthy' : status === 'checking' ? 'Checking API' : 'API unavailable'}</h2><p>API readiness is reported separately from broker collection.</p></div></article><article className="panel health-state"><span className="health-status-icon blue">◇</span><div><div className="eyebrow">HOURLY SCHEDULER</div><h2>{health?.schedulerOperating ? 'Operating' : health?.scheduledCollectionEnabled ? 'Enabled · not operating' : 'Disabled'}</h2><p>{health?.nextScheduledAtUtc ? `Next UTC collection ${formatUtc(health.nextScheduledAtUtc)}` : 'No next collection is scheduled.'}</p></div></article></div>
    <section className="panel manual-collection-panel"><div className="manual-collection-heading"><div><div className="eyebrow">LOCAL V2 SNAPSHOTS</div><h2>{health?.scheduledCollectionEnabled ? 'Automated financial collection' : 'Manual financial collection'}</h2><p>OANDA Practice · GBP &nbsp;|&nbsp; Alpaca Paper · USD</p></div><button onClick={collect} disabled={busy || !health || health.scheduledCollectionEnabled}>{busy ? 'Collecting…' : 'Collect now'}</button></div>
      <div className="manual-last-success"><span>Last attempted</span><b>{health?.lastAttemptedAtUtc ? formatUtc(health.lastAttemptedAtUtc) : 'None recorded'}</b><span>Last successful collection</span><b>{health?.lastSuccessfulCollectionAtUtc ? formatUtc(health.lastSuccessfulCollectionAtUtc) : 'None recorded'}</b></div>
      <div className="manual-last-success"><span>Persisted snapshots</span><b>{health?.accountSnapshotCount ?? 0} accounts · {health?.positionSnapshotCount ?? 0} positions</b><span>Recent warnings / failures</span><b>{health?.recentWarningCount ?? 0} / {health?.recentFailureCount ?? 0}</b></div>
      {error && <div className="manual-collection-error" role="alert">{error}</div>}
      {lastResult && <div className="manual-collection-result"><b>Latest request</b><span>{formatUtc(lastResult.completedAtUtc)} · {lastResult.durationMilliseconds.toLocaleString()} ms</span></div>}
      <div className="manual-provider-grid">{['OANDA', 'ALPACA'].map((key) => {
        const current = results.find((item) => item.provider.toUpperCase().includes(key));
        const saved = health?.providers.find((item) => item.provider.toUpperCase().includes(key));
        const outcome = current?.status ?? saved?.status ?? 'No collection';
        const accountCount = current?.accountCount ?? saved?.accountCount ?? 0;
        const positionCount = current?.positionCount ?? saved?.positionCount ?? 0;
        const warnings = current?.warningCount ?? saved?.warningCount ?? 0;
        const retries = current?.retryCount ?? saved?.retryCount ?? 0;
        const duration = current?.durationMilliseconds ?? saved?.durationMilliseconds;
        const collected = current?.collectedAtUtc ?? saved?.completedAtUtc;
        const reconciled = current?.valuesReconciled;
        return <article className="manual-provider-card" key={key}><div className="manual-provider-title"><b>{key === 'OANDA' ? 'OANDA Practice' : 'Alpaca Paper'}</b><span className={'manual-status ' + (outcome === 'Success' ? 'ok' : outcome === 'Partial' ? 'warn' : '')}>{outcome}</span></div><div className="manual-provider-stats"><span>{accountCount} accounts</span><span>{positionCount} positions</span><span>{warnings} warnings</span><span>{retries} retries</span>{duration !== undefined && <span>{duration.toLocaleString()} ms</span>}</div><small>{collected ? `Captured ${formatUtc(collected)}` : saved?.safeSummary ?? 'No collection recorded yet.'}</small>{current?.message && <small>{current.message}</small>}{reconciled === true && <small className="manual-reconciled">Persisted fields match this provider response.</small>}</article>;
      })}</div>
      <div className="manual-collection-footnote">{health?.lastSchedulerOutcome ? `Latest scheduler outcome: ${health.lastSchedulerOutcome}. ` : ''}Provider requests are read-only. Values are stored only in the V2 snapshot tables. Repeated requests within the same UTC hour preserve the first snapshot. Partial means valid observations persisted with data-quality warnings; Failed means collection or persistence did not complete.</div>
    </section>
    <section className="panel compact-note"><b>Data scope</b><span>Legacy historical unrealised P/L is separate from these current broker snapshots. Review provider warnings before interpreting derived returns.</span></section>
  </>;
}

function formatUtc(value: string) { return `${new Date(value).toLocaleString(undefined, { timeZone: 'UTC' })} UTC`; }

function Settings({ dark, onToggle }: { dark: boolean; onToggle: () => void }) {
  return <section className="panel settings-panel"><div className="eyebrow">PREFERENCES · DEVELOPMENT WORKSPACE</div><h2>Workspace settings</h2><div className="setting-row"><span><b>Theme</b><small>Saved in this browser and retained when you return.</small></span><button className="theme-setting" onClick={onToggle}>{dark ? 'Dark appearance' : 'Light appearance'} ◐</button></div><div className="setting-row"><span><b>Display currencies</b><small>Provider values remain separate across OANDA and Alpaca.</small></span><span className="setting-value">GBP · USD</span></div><div className="setting-row"><span><b>V2 collection timezone</b><small>Broker snapshot observation times and hourly collection scheduling.</small></span><span className="setting-value">UTC</span></div><div className="setting-row"><span><b>Legacy history timezone</b><small>The source timezone for historical legacy timestamps has not been verified.</small></span><span className="setting-value">Unverified</span></div><div className="setting-row"><span><b>Historical source</b><small>Read-only local database access through authenticated V2 API endpoints.</small></span><span className="synthetic-tag">Local history</span></div><div className="setting-row"><span><b>Collection configuration</b><small>Local development broker snapshots; no editable production settings are exposed here.</small></span><span className="synthetic-tag">Development only</span></div><div className="setting-row"><span><b>Authentication</b><small>V2 access is protected by a local development token. It is not included in frontend bundles.</small></span><span className="synthetic-tag">Private · local</span></div></section>;
}
