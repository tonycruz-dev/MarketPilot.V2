import { describe, expect, it } from 'vitest';
import { createElement } from 'react';
import { renderToStaticMarkup } from 'react-dom/server';
import { ChatResponseContent } from './MarketIntelligencePages';

describe('AI response presentation', () => {
  it('renders Markdown headings, lists, emphasis, tables, quotations and safe links', () => {
    const content = '### Risk summary\n- **Market price** is a quote.\n- Unrealised P/L uses position cost basis.\n\n> Consider the observation time.\n\n[Official site](https://www.example.org)\n\n|Measure|Meaning|\n|---|---|\n|Price|Latest quote|';
    const html = renderToStaticMarkup(createElement(ChatResponseContent, { content }));
    expect(html).toContain('<h3>Risk summary</h3>');
    expect(html).toContain('<strong>Market price</strong>');
    expect(html).toContain('<ul');
    expect(html).toContain('<blockquote>');
    expect(html).toContain('<table');
    expect(html).toContain('<th>Measure</th>');
    expect(html).toContain('title="Model-provided link; not a verified citation"');
  });
  it('does not render raw HTML or executable link schemes', () => {
    const html = renderToStaticMarkup(createElement(ChatResponseContent, { content: '<script>alert(1)</script>\n\n[run](javascript:alert(1))' }));
    expect(html).not.toContain('<script>');
    expect(html).not.toContain('javascript:');
    expect(html).not.toContain('alert(1)');
  });
});
