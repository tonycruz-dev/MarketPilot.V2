import { useEffect, useMemo, useRef, useState } from 'react';
import { Link, NavLink, useLocation, useNavigate } from 'react-router-dom';
import { getHistoryJson, postPublicJson, setHistoryToken } from './api/client';
import { safeWorkspaceReturnTo } from './publicRoutePolicy';
import { TradingViewEmbed, PublicWidgetAttribution, type TradingViewWidgetKind } from './TradingViewEmbed';
import { publicCryptoSymbols, publicIndexSymbols, publicIndexWidgetSymbols, type PublicTradingViewSymbol } from './tradingViewSymbols';
import './public-site.css';

type PublicPage = 'home' | 'about' | 'privacy' | 'terms' | 'sign-in';

export function PublicSite({ page }: { page: PublicPage }) {
  const [dark, setDark] = useState(() => localStorage.getItem('marketpilot.theme') === 'dark');
  const [menuOpen, setMenuOpen] = useState(false);
  const [tradingViewAllowed, setTradingViewAllowed] = useState(() => sessionStorage.getItem('marketpilot.tradingview') === 'enabled');
  const enableTradingView = () => { sessionStorage.setItem('marketpilot.tradingview', 'enabled'); setTradingViewAllowed(true); };
  const disableTradingView = () => { sessionStorage.removeItem('marketpilot.tradingview'); setTradingViewAllowed(false); };
  useEffect(() => { localStorage.setItem('marketpilot.theme', dark ? 'dark' : 'light'); }, [dark]);
  useEffect(() => {
    const title = page === 'home' ? 'MarketPilot | Market insights, clearly presented' : `${page === 'sign-in' ? 'Sign in' : page[0].toUpperCase() + page.slice(1)} | MarketPilot`;
    document.title = title;
    const meta = document.querySelector<HTMLMetaElement>('meta[name="description"]');
    if (meta) meta.content = page === 'home'
      ? 'MarketPilot presents global indices, cryptocurrency market context, historical charts and portfolio analytics in one clear workspace.'
      : `Learn about MarketPilot ${page === 'sign-in' ? 'workspace access' : page}.`;
  }, [page]);
  return <div className={`app public-app${dark ? ' dark' : ''}`}>
    <header className="public-header">
      <Link className="public-brand" to="/" aria-label="MarketPilot home"><span className="public-brand-mark">M</span><span>market<span>pilot</span><small>MARKET INSIGHTS</small></span></Link>
      <button className="public-menu-toggle" aria-label={menuOpen ? 'Close public navigation' : 'Open public navigation'} aria-expanded={menuOpen} onClick={() => setMenuOpen(value => !value)}>{menuOpen ? '×' : '☰'}</button>
      <nav className={menuOpen ? 'public-nav open' : 'public-nav'} aria-label="Public navigation">
        <NavLink to="/" onClick={() => setMenuOpen(false)}>Home</NavLink>
        <a href="/#markets" onClick={() => setMenuOpen(false)}>Markets</a>
        <NavLink to="/about" onClick={() => setMenuOpen(false)}>About</NavLink>
        <button className="public-theme-toggle" aria-label={`Switch to ${dark ? 'light' : 'dark'} theme`} onClick={() => setDark(value => !value)}>{dark ? '☼' : '◐'}</button>
        <Link className="public-signin" to={`/sign-in${page === 'home' ? '' : `?returnTo=${encodeURIComponent(window.location.pathname)}`}`} onClick={() => setMenuOpen(false)}>Sign in</Link>
      </nav>
    </header>

    {page === 'home' && <div className="public-ticker-shell" aria-label="Public market ticker">
      {tradingViewAllowed ? <TradingViewEmbed kind="ticker" dark={dark} className="public-ticker-embed" /> :
        <div className="public-ticker-placeholder"><span>Market ticker · Dow Jones, S&amp;P 500 and US 100 CFDs · Bitcoin · Ethereum</span><small>Enable TradingView widgets below to load third-party quotes.</small></div>}
    </div>}

    <main className="public-main">
      {page === 'home' && <>
        <section className="public-widget-consent" aria-label="TradingView widget privacy notice">
          <div><b>{tradingViewAllowed ? 'TradingView widgets enabled for this browser session' : 'Optional public market widgets'}</b><p>Widgets load directly from TradingView only after you enable them. TradingView says widgets do not set cookies; it receives your IP address, page URL, widget type and selected symbols to provide the service. <Link to="/privacy">Privacy details</Link></p></div>
          <button className="public-secondary" onClick={tradingViewAllowed ? disableTradingView : enableTradingView}>{tradingViewAllowed ? 'Unload widgets' : 'Load market widgets'}</button>
        </section>
        <section className="public-hero">
          <div className="public-hero-copy"><div className="public-eyebrow"><i/> MARKET INSIGHTS, CLEARLY PRESENTED</div><h1>See the markets.<br/><span>Understand the movement.</span></h1><p>Explore global indices and cryptocurrency context from public market sources, then bring your research into a focused financial analytics workspace.</p><div className="public-hero-actions"><a className="public-primary" href="#markets">Explore markets <span aria-hidden="true">↓</span></a><Link className="public-secondary" to="/about">Discover MarketPilot</Link></div><small className="public-hero-note">Independent market analysis · Clear data sources · Private workspace</small></div>
          <div className="public-hero-visual public-source-overview"><div className="public-visual-top"><span><i/> Public market context</span><span>THIRD-PARTY SOURCES</span></div><h2>One view across global benchmarks and digital assets.</h2><div className="public-source-overview-grid"><div><b>8</b><span>global index benchmarks</span></div><div><b>8</b><span>USD crypto markets</span></div><div><b>TradingView</b><span>embedded source with attribution</span></div></div><p>Instrument quotes, chart periods, trading status and data availability are supplied by the source widget. No MarketPilot account data is used.</p></div>
        </section>
        <section id="markets" className="public-section public-markets"><div className="public-section-heading"><div><div className="public-eyebrow">PUBLIC MARKET COVERAGE</div><h2>Global benchmarks</h2><p>Index symbols where available; TradingView-derived series are identified.</p></div></div>
          <PublicSymbolGrid symbols={publicIndexSymbols} />
          <p className="public-source-note">These are index symbols, not quotes from the similarly named OANDA CFDs. Index exchanges may report delayed prices or be closed; check the widget’s source and market-status details.</p>
          <p className="public-source-note">Embedded index coverage is limited to the three Forex.com CFDs listed below because these symbols appear in TradingView’s official widget examples. The other six cash-index references above open on TradingView; widget availability is not confirmed for them. CFDs are not the underlying cash indices or the private OANDA instruments.</p>
          <PublicChartSection title="Global indices" description="Select a supported Forex.com index CFD and use the embedded chart’s period, zoom and navigation controls." symbols={publicIndexWidgetSymbols} selected="FOREXCOM:SPXUSD" allowed={tradingViewAllowed} dark={dark} />
        </section>
        <section className="public-section public-crypto-section"><div className="public-section-heading"><div><div className="public-eyebrow">CRYPTOCURRENCY</div><h2>USD spot markets</h2><p>Public Coinbase spot pairs, surfaced through TradingView. These are not Alpaca quotes.</p></div></div>
          <PublicSymbolGrid symbols={publicCryptoSymbols} />
          <p className="public-source-note">Coinbase is the selected TradingView source for each USD pair. Crypto trades continuously, but quote timing, availability and venue details remain subject to the widget source.</p>
          <PublicChartSection title="Cryptocurrency" description="Review the eight requested assets with a Coinbase USD spot chart." symbols={publicCryptoSymbols} selected="COINBASE:BTCUSD" allowed={tradingViewAllowed} dark={dark} />
        </section>
        <section className="public-section public-research-section"><div className="public-section-heading"><div><div className="public-eyebrow">PUBLIC RESEARCH</div><h2>Events and financial developments</h2><p>TradingView-hosted widgets keep third-party news and calendar data outside MarketPilot APIs.</p></div></div>
          <div className="public-research-grid">
            <article className="public-research-card"><div className="public-research-card-heading"><div><h3>Upcoming economic events</h3><p>Review release dates, reported times and importance in the widget timezone.</p></div><a href="https://www.tradingview.com/economic-calendar/" target="_blank" rel="noopener noreferrer">Open calendar ↗</a></div>
              <DeferredTradingViewWidget kind="calendar" allowed={tradingViewAllowed} dark={dark} />
              <div className="public-official-links"><b>Official calendars</b><a href="https://www.federalreserve.gov/monetarypolicy/fomccalendars.htm" target="_blank" rel="noopener noreferrer">Federal Reserve ↗</a><a href="https://www.bankofengland.co.uk/monetary-policy/upcoming-mpc-dates" target="_blank" rel="noopener noreferrer">Bank of England ↗</a><a href="https://www.ecb.europa.eu/press/calendars/mgcgc/html/index.en.html" target="_blank" rel="noopener noreferrer">European Central Bank ↗</a><a href="https://www.ons.gov.uk/releasecalendar" target="_blank" rel="noopener noreferrer">UK Office for National Statistics ↗</a><a href="https://www.bls.gov/schedule/news_release/" target="_blank" rel="noopener noreferrer">U.S. Bureau of Labor Statistics ↗</a></div>
            </article>
            <article className="public-research-card"><div className="public-research-card-heading"><div><h3>Latest financial developments</h3><p>A short TradingView top-stories feed with links to the story pages.</p></div><a href="https://www.tradingview.com/news/" target="_blank" rel="noopener noreferrer">Open news ↗</a></div><DeferredTradingViewWidget kind="news" allowed={tradingViewAllowed} dark={dark} /></article>
          </div>
          <PublicWidgetAttribution text="Economic events and news are supplied by TradingView and its displayed sources; selection is limited and not comprehensive." />
        </section>
        <section className="public-ai-promo"><div className="public-ai-promo-copy"><div className="public-eyebrow">MARKETPILOT AI · AUTHENTICATED WORKSPACE</div><h2>Understand what moves the markets.</h2><p>Explore central-bank decisions, economic releases and market relationships in a private conversation with MarketPilot AI.</p><div className="public-ai-question-grid"><span>What are important financial developments today?</span><span>Which economic announcements could influence global markets?</span><span>What factors can affect cryptocurrency prices?</span><span>How do interest-rate decisions influence global indices?</span></div><small>Sign-in required. The public website sends no AI requests and shares no private portfolio or broker data.</small></div><Link className="public-primary" to="/sign-in?returnTo=%2Fai">Sign in to MarketPilot AI <span aria-hidden="true">→</span></Link></section>
        <section className="public-section public-features"><div className="public-section-heading"><div><div className="public-eyebrow">THE MARKETPILOT WORKSPACE</div><h2>Clarity for deeper financial analysis</h2><p>One place to move from market context to carefully labelled portfolio analytics.</p></div></div><div className="public-feature-grid"><article><span>◈</span><h3>Market context</h3><p>Compare instruments while keeping their quote currency, source and observation time visible.</p></article><article><span>◷</span><h3>Historical perspective</h3><p>Explore authenticated workspace history with explicit limits around what the records measure.</p></article><article><span>⇄</span><h3>Portfolio analytics</h3><p>Review OANDA and Alpaca analytics separately, with GBP and USD values kept distinct.</p></article><article><span>✦</span><h3>Research assistance</h3><p>MarketPilot AI is reserved for authenticated workspace users and uses controlled research tools.</p></article></div></section>
        <section className="public-about-callout"><div><div className="public-eyebrow">ABOUT MARKETPILOT</div><h2>Built for thoughtful market review.</h2><p>MarketPilot brings market observations, historical analysis and financial research into one private workspace. It keeps data sources, time periods and financial measures visible so each figure can be understood in context.</p></div><Link to="/about" className="public-secondary">About MarketPilot <span aria-hidden="true">→</span></Link></section>
        <section className="public-disclaimer"><b>Important information</b><p>Public prices and news are provided by third-party sources, may be delayed or incomplete, and are not investment advice. Index benchmarks, CFDs, crypto spot pairs and private broker observations are different instruments and are not interchangeable. Consider your circumstances and seek independent advice where appropriate.</p></section>
      </>}
      {page === 'about' && <InfoPage eyebrow="ABOUT" title="Clear context for careful analysis" paragraphs={['MarketPilot is a financial analytics workspace for reviewing global indices, cryptocurrency, historical observations and portfolio information.', 'The workspace keeps data sources, currencies, timestamps and measurement limitations visible. Public pages use TradingView hosted widgets; MarketPilot does not relay these widget prices through its own API.', 'MarketPilot AI is a private, authenticated feature. Public pages do not start AI sessions or send private portfolio information to an AI service.']} />}
      {page === 'privacy' && <InfoPage eyebrow="PRIVACY" title="Privacy at MarketPilot" paragraphs={['This local preview does not provide a public account or registration service. Public pages do not send portfolio data, credentials or account identifiers to third parties.', 'TradingView embeds are optional and load only after you choose Load market widgets. TradingView states that widgets do not set cookies, but it receives the embedding page URL, widget type, displayed symbols and visitor IP address to operate the widget; it says the IP is retained briefly for service protection. Unloading widgets removes them from the page for the remainder of that browser session.', 'This local preview uses TradingView widgets for market quotes, charts, economic events and news. Its current policies restrict commercial use without separate permission, so this integration is for local owner review only and is not approved for public deployment. Before launch, review the current third-party terms, data-provider rights, privacy disclosures, lawful basis and any consent obligations.', 'Authenticated workspace features remain separate. Production authentication and final privacy terms must be reviewed and approved during Phase 8A.']} />}
      {page === 'terms' && <InfoPage eyebrow="TERMS" title="Website information and limitations" paragraphs={['Market information on this preview is not investment advice, an offer, or a recommendation to buy or sell any financial instrument.', 'Embedded market widgets and research are provided by TradingView and its displayed data sources. Availability and delay vary by symbol and market. Index benchmarks, CFDs and crypto venue pairs are distinct instruments.', 'TradingView’s current policies say commercial use of its services is not permitted without separate permission. Widgets are included here for local owner review only. Provider permission, final terms, risk disclosures and production website policies must be resolved before public deployment.']} />}
      {page === 'sign-in' && <SignInPage />}
    </main>
    <footer className="public-footer"><Link className="public-brand footer-brand" to="/" aria-label="MarketPilot home"><span className="public-brand-mark">M</span><span>market<span>pilot</span><small>MARKET INSIGHTS</small></span></Link><p>Financial information is for general information only and is not investment advice.</p><nav aria-label="Footer navigation"><Link to="/about">About</Link><Link to="/privacy">Privacy</Link><Link to="/terms">Terms</Link><Link to="/sign-in">Sign in</Link></nav><small>© {new Date().getFullYear()} MarketPilot. Market data publication is subject to provider permission.</small></footer>
  </div>;
}

function PublicSymbolGrid({ symbols }: { symbols: PublicTradingViewSymbol[] }) {
  return <div className="public-source-symbol-grid">{symbols.map(item => <a className="public-source-symbol" key={item.symbol} href={item.url} target="_blank" rel="noopener noreferrer"><span><b>{item.name}</b><small>{item.symbol}</small></span><span className="public-source-symbol-meta">{item.sourceType} · {item.currency} ↗</span></a>)}</div>;
}

function PublicChartSection({ title, description, symbols, selected, allowed, dark }: { title: string; description: string; symbols: PublicTradingViewSymbol[]; selected: string; allowed: boolean; dark: boolean }) {
  const [current, setCurrent] = useState(selected);
  const instrument = symbols.find(item => item.symbol === current) ?? symbols[0];
  return <section className="public-index-chart"><div className="public-chart-section-header"><div><div className="public-eyebrow">INTERACTIVE TRADINGVIEW CHART</div><h3>{title}</h3><p>{description}</p></div><label><span>Instrument</span><select value={instrument.symbol} onChange={event => setCurrent(event.target.value)} aria-label={`Select ${title.toLowerCase()} chart instrument`}>{symbols.map(item => <option key={item.symbol} value={item.symbol}>{item.name} · {item.currency}</option>)}</select></label></div>
    <DeferredTradingViewWidget kind="chart" allowed={allowed} dark={dark} symbol={instrument} />
    <PublicWidgetAttribution text={`${instrument.name} (${instrument.symbol}) · ${instrument.sourceType}. Data source and market status are displayed by TradingView; exchange delay may apply.`} />
  </section>;
}

function InfoPage({ eyebrow, title, paragraphs }: { eyebrow: string; title: string; paragraphs: string[] }) {
  return <section className="public-info-page"><div className="public-eyebrow">{eyebrow}</div><h1>{title}</h1>{paragraphs.map(paragraph => <p key={paragraph}>{paragraph}</p>)}</section>;
}

function DeferredTradingViewWidget({ kind, allowed, dark, symbol }: { kind: TradingViewWidgetKind; allowed: boolean; dark: boolean; symbol?: PublicTradingViewSymbol }) {
  const { ref, visible } = useInView<HTMLDivElement>();
  return <div ref={ref} className={`public-widget-slot ${kind}`}>
    {!allowed ? <div className="public-widget-placeholder"><b>TradingView {kind === 'news' ? 'news' : kind === 'calendar' ? 'economic calendar' : 'market widget'}</b><span>Use “Load market widgets” above to request this third-party content.</span></div>
      : visible ? <TradingViewEmbed kind={kind} dark={dark} symbol={symbol} /> : <div className="public-widget-placeholder" role="status">TradingView {kind} loads when this section is near view.</div>}
  </div>;
}

function useInView<T extends HTMLElement>() {
  const ref = useRef<T>(null);
  const [visible, setVisible] = useState(false);
  useEffect(() => {
    const element = ref.current;
    if (!element) return;
    if (!('IntersectionObserver' in window)) { setVisible(true); return; }
    const observer = new IntersectionObserver(entries => {
      if (entries.some(entry => entry.isIntersecting)) { setVisible(true); observer.disconnect(); }
    }, { rootMargin: '160px 0px' });
    observer.observe(element);
    return () => observer.disconnect();
  }, []);
  return { ref, visible };
}

function SignInPage() {
  const location = useLocation();
  const navigate = useNavigate();
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [twoFactorCode, setTwoFactorCode] = useState('');
  const [twoFactorStep, setTwoFactorStep] = useState(false);
  const [useRecoveryCode, setUseRecoveryCode] = useState(false);
  const [showPassword, setShowPassword] = useState(false);
  const [rememberMe, setRememberMe] = useState(false);
  const [token, setToken] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');
  const [forgot, setForgot] = useState(false);
  const [resetMode, setResetMode] = useState(false);
  const [resetToken, setResetToken] = useState('');
  const [newPassword, setNewPassword] = useState('');
  const [confirmationMode, setConfirmationMode] = useState(false);
  const [confirmationToken, setConfirmationToken] = useState('');
  const returnTo = useMemo(() => safeWorkspaceReturnTo(new URLSearchParams(location.search).get('returnTo'), window.location.origin), [location.search]);
  const development = import.meta.env.DEV;
  const submit = async (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault(); setBusy(true); setError(''); setNotice('');
    try {
      const result = await postPublicJson<{ authenticated?: boolean; requiresTwoFactor?: boolean }>('/api/v2/auth/login', { email, password, rememberMe, twoFactorCode: twoFactorStep ? (twoFactorCode || null) : null, useRecoveryCode });
      if (result.requiresTwoFactor) { setTwoFactorStep(true); setNotice('Enter the authenticator code for your account, or choose a recovery code.'); return; }
      setPassword(''); setTwoFactorCode(''); setTwoFactorStep(false); window.dispatchEvent(new Event('marketpilot-auth-changed')); navigate(returnTo, { replace: true });
    } catch (caught) { setError(twoFactorStep ? 'The code was not accepted or the verification session expired. Sign in again to request a new code.' : caught instanceof Error ? caught.message : 'Sign-in could not be completed.'); if (twoFactorStep) { setTwoFactorStep(false); setTwoFactorCode(''); setUseRecoveryCode(false); } }
    finally { setBusy(false); }
  };
  const sendReset = async (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault(); setBusy(true); setError(''); setNotice('');
    try { await postPublicJson('/api/v2/auth/forgot-password', { email }); setNotice('If the account is eligible, password reset instructions will be sent.'); }
    catch { setError('The request could not be completed. Try again later.'); }
    finally { setBusy(false); }
  };
  const completeReset = async (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault(); setBusy(true); setError(''); setNotice('');
    try { await postPublicJson('/api/v2/auth/reset-password', { email, token: resetToken, newPassword }); setPassword(''); setResetToken(''); setNewPassword(''); setResetMode(false); setForgot(false); setNotice('Password updated. You can now sign in.'); }
    catch (caught) { setError(caught instanceof Error ? caught.message : 'The reset request is invalid or expired.'); }
    finally { setBusy(false); }
  };
  const confirmEmail = async (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault(); setBusy(true); setError(''); setNotice('');
    try { await postPublicJson('/api/v2/auth/confirm-email', { email, token: confirmationToken }); setConfirmationToken(''); setConfirmationMode(false); setForgot(false); setNotice('Email confirmed. You can now sign in.'); }
    catch { setError('The confirmation request is invalid or expired.'); }
    finally { setBusy(false); }
  };
  const submitLocalToken = async (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault(); setBusy(true); setError(''); setHistoryToken(token);
    try { let verified = false; try { const session = await getHistoryJson<{ authenticated: boolean }>('/api/v2/auth/me'); verified = session.authenticated; } catch { await getHistoryJson('/api/v2/analytics/metrics'); verified = true; } if (!verified) throw new Error('No session'); window.dispatchEvent(new Event('marketpilot-auth-changed')); navigate(returnTo, { replace: true }); }
    catch { setHistoryToken(''); setError('The local Development access token could not be verified.'); }
    finally { setToken(''); setBusy(false); }
  };
  return <section className="public-signin-page"><div className="public-eyebrow">PRIVATE WORKSPACE</div><h1>{forgot ? 'Reset your password' : 'Sign in to MarketPilot'}</h1><p>Access to workspace features is controlled by your account permissions.</p>
    {resetMode ? <form onSubmit={completeReset}><label htmlFor="reset-email">Email address</label><input id="reset-email" type="email" autoComplete="email" value={email} onChange={event => setEmail(event.target.value)} required/><label htmlFor="reset-token">Reset token</label><textarea id="reset-token" value={resetToken} onChange={event => setResetToken(event.target.value)} required/><label htmlFor="new-password">New password</label><input id="new-password" type="password" autoComplete="new-password" value={newPassword} onChange={event => setNewPassword(event.target.value)} required/>{error && <div className="public-signin-error" role="alert">{error}</div>}<button className="public-primary" type="submit" disabled={busy}>{busy ? 'Updating…' : 'Set new password'}</button><button type="button" className="public-text-button" onClick={() => setResetMode(false)}>Back</button></form>
    : confirmationMode ? <form onSubmit={confirmEmail}><label htmlFor="confirm-email">Email address</label><input id="confirm-email" type="email" value={email} onChange={event => setEmail(event.target.value)} required/><label htmlFor="confirm-token">Confirmation token</label><textarea id="confirm-token" value={confirmationToken} onChange={event => setConfirmationToken(event.target.value)} required/>{error && <div className="public-signin-error" role="alert">{error}</div>}<button className="public-primary" type="submit" disabled={busy}>{busy ? 'Confirming…' : 'Confirm email'}</button><button type="button" className="public-text-button" onClick={() => setConfirmationMode(false)}>Back</button></form>
    : forgot ? <form onSubmit={sendReset}><label htmlFor="reset-email">Email address</label><input id="reset-email" type="email" autoComplete="email" value={email} onChange={event => setEmail(event.target.value)} required/>{notice && <div role="status">{notice}</div>}{error && <div className="public-signin-error" role="alert">{error}</div>}<button className="public-primary" type="submit" disabled={busy}>{busy ? 'Sending…' : 'Request reset instructions'}</button><button type="button" className="public-text-button" onClick={() => { setResetMode(true); setError(''); setNotice(''); }}>I have a reset token</button><button type="button" className="public-text-button" onClick={() => { setConfirmationMode(true); setError(''); setNotice(''); }}>Confirm email with a token</button><button type="button" className="public-text-button" onClick={() => { setForgot(false); setError(''); setNotice(''); }}>Return to sign in</button></form> : <form onSubmit={submit}>
      {!twoFactorStep && <><label htmlFor="signin-email">Email address</label><input id="signin-email" name="email" type="email" autoComplete="username" value={email} onChange={event => setEmail(event.target.value)} required/>
      <label htmlFor="signin-password">Password</label><div className="password-field"><input id="signin-password" name="password" type={showPassword ? 'text' : 'password'} autoComplete="current-password" value={password} onChange={event => setPassword(event.target.value)} required/><button type="button" aria-label={showPassword ? 'Hide password' : 'Show password'} aria-pressed={showPassword} onClick={() => setShowPassword(value => !value)}>{showPassword ? 'Hide' : 'Show'}</button></div>
      <label className="remember-me"><input type="checkbox" checked={rememberMe} onChange={event => setRememberMe(event.target.checked)}/> Remember me on this device</label></>}
      {twoFactorStep && <><p role="status">Two-factor verification</p><label htmlFor="signin-two-factor">{useRecoveryCode ? 'Recovery code' : 'Authenticator code'}</label><input id="signin-two-factor" name="twoFactorCode" inputMode={useRecoveryCode ? 'text' : 'numeric'} autoComplete="one-time-code" value={twoFactorCode} onChange={event => setTwoFactorCode(event.target.value)} required/><label className="remember-me"><input type="checkbox" checked={useRecoveryCode} onChange={event => setUseRecoveryCode(event.target.checked)}/> Use a recovery code</label></>}
      {error && <div className="public-signin-error" role="alert">{error}</div>}<button className="public-primary" type="submit" disabled={busy}>{busy ? (twoFactorStep ? 'Verifying…' : 'Signing in…') : (twoFactorStep ? 'Verify and sign in' : 'Sign in')}</button>{twoFactorStep ? <button type="button" className="public-text-button" onClick={() => { setTwoFactorStep(false); setTwoFactorCode(''); setUseRecoveryCode(false); setError(''); setNotice(''); }}>Back to password</button> : <button type="button" className="public-text-button" onClick={() => { setForgot(true); setError(''); }}>Forgot password?</button>}
    </form>}
    {notice && !forgot && <div className="public-signin-notice" role="status">{notice}</div>}
    {development && <details className="legacy-local-signin"><summary>Development-only temporary access</summary><p>For owner review only. This compatibility path uses the existing local token; it does not grant an Administrator role.</p><form onSubmit={submitLocalToken}><label htmlFor="public-dev-token">Local Development access token</label><input id="public-dev-token" type="password" autoComplete="off" value={token} onChange={event => setToken(event.target.value)} required/><button className="public-secondary" type="submit" disabled={busy}>{busy ? 'Verifying…' : 'Continue with temporary access'}</button></form></details>}
  </section>;
}
