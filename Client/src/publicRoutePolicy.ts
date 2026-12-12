export const protectedWorkspacePaths = new Set([
  '/overview', '/indices', '/cryptocurrency', '/market-intelligence', '/ai',
  '/portfolio', '/historical', '/health', '/settings', '/synthetic',
]);

export function requiresWorkspaceAuthentication(pathname: string): boolean {
  return protectedWorkspacePaths.has(pathname);
}

export function safeWorkspaceReturnTo(candidate: string | null, origin: string): string {
  if (!candidate || !candidate.startsWith('/') || candidate.startsWith('//')) return '/overview';
  try {
    const url = new URL(candidate, origin);
    return url.origin === origin && requiresWorkspaceAuthentication(url.pathname)
      ? `${url.pathname}${url.search}${url.hash}`
      : '/overview';
  } catch {
    return '/overview';
  }
}
