import { PAGES, canonical } from './pages';
import { checkPage, robotsTxt, sitemapXml } from './seo-files';

/** A prerendered page as the build makes it. */
const html = (path: string, opts: { description?: string; h1s?: number } = {}) =>
  `<html><head><title>T</title>${opts.description === undefined ? '<meta name="description" content="About it">' : `<meta name="description" content="${opts.description}">`}` +
  `<link rel="canonical" href="${canonical(path)}"></head><body>${'<h1>Hi</h1>'.repeat(opts.h1s ?? 1)}</body></html>`;

describe('build-time page check', () => {
  it('passes every registry page that has a title, description, canonical and one H1, and lists each in the sitemap', () => {
    const sitemap = sitemapXml();
    for (const p of PAGES) {
      expect(p.title.trim()).not.toBe('');
      expect(p.description.trim()).not.toBe('');
      expect(checkPage(html(p.path), p, sitemap)).toEqual([]);
    }
    expect(new Set(PAGES.map((p) => p.title)).size).toBe(PAGES.length);
    expect(sitemap).not.toContain('/app');
    expect(sitemap).not.toContain(canonical('404'));
    expect(robotsTxt(true)).toContain('Disallow: /app/');
  });

  it('fails a page missing its description (and one with two H1s)', () => {
    const pricing = PAGES.find((p) => p.path === 'pricing')!;
    expect(checkPage(html('pricing', { description: '' }), pricing, sitemapXml())).toEqual(['/pricing: missing meta description']);
    expect(checkPage(html('pricing', { h1s: 2 }), pricing, sitemapXml())).toEqual(['/pricing: has 2 <h1>, needs exactly one']);
  });
});
