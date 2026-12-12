import { describe, expect, it } from 'vitest';
import { requiresWorkspaceAuthentication, safeWorkspaceReturnTo } from './publicRoutePolicy';

describe('public and protected route policy', () => {
  it('requires workspace authentication for every private workspace route', () => {
    for (const route of ['/overview', '/indices', '/cryptocurrency', '/market-intelligence', '/ai', '/portfolio', '/historical', '/health', '/settings', '/synthetic']) {
      expect(requiresWorkspaceAuthentication(route)).toBe(true);
    }
    for (const route of ['/', '/about', '/privacy', '/terms', '/sign-in']) expect(requiresWorkspaceAuthentication(route)).toBe(false);
  });

  it('preserves only same-origin protected return routes', () => {
    expect(safeWorkspaceReturnTo('/market-intelligence?tab=news#latest', 'http://localhost')).toBe('/market-intelligence?tab=news#latest');
    expect(safeWorkspaceReturnTo('https://attacker.invalid/ai', 'http://localhost')).toBe('/overview');
    expect(safeWorkspaceReturnTo('//attacker.invalid/ai', 'http://localhost')).toBe('/overview');
    expect(safeWorkspaceReturnTo('/privacy', 'http://localhost')).toBe('/overview');
    expect(safeWorkspaceReturnTo(null, 'http://localhost')).toBe('/overview');
  });
});
