// Build-time SEO files and the page check. Plain functions on strings: used by scripts/seo.ts after `ng build`
// and by the unit test. No Angular imports.
import { INDEXABLE, PAGES, type PageInfo, canonical, SITE_URL } from './pages';

/** sitemap.xml from the registry (pages with sitemap: true only; /app is never listed). */
export function sitemapXml(pages: readonly PageInfo[] = PAGES): string {
  const urls = pages.filter((p) => p.sitemap).map((p) => `  <url><loc>${canonical(p.path)}</loc></url>`);
  return `<?xml version="1.0" encoding="UTF-8"?>\n<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">\n${urls.join('\n')}\n</urlset>\n`;
}

/** robots.txt: the app and API are disallowed; everything is disallowed while the brand/domain is a placeholder. */
export function robotsTxt(indexable = INDEXABLE): string {
  return indexable
    ? `User-agent: *\nDisallow: /app/\nDisallow: /api/\n\nSitemap: ${SITE_URL}/sitemap.xml\n`
    : `# Placeholder brand/domain: nothing is indexed yet (pages also carry noindex).\nUser-agent: *\nDisallow: /\n`;
}

/** Reads one attribute of the first tag matching a selector-ish regex. */
const attr = (html: string, tag: RegExp, name: string): string | null => {
  const t = html.match(tag)?.[0];
  return t ? (t.match(new RegExp(`${name}="([^"]*)"`))?.[1] ?? null) : null;
};

/**
 * Checks one prerendered page. Returns the problems (empty = ok).
 * @param html The page's built HTML.
 * @param page Its registry entry.
 * @param sitemap The built sitemap.xml.
 */
export function checkPage(html: string, page: PageInfo, sitemap: string): string[] {
  const where = `/${page.path}`;
  const errors: string[] = [];
  const title = html.match(/<title>([^<]*)<\/title>/)?.[1]?.trim();
  if (!title) errors.push(`${where}: missing <title>`);
  if (!attr(html, /<meta name="description"[^>]*>/, 'content')?.trim()) errors.push(`${where}: missing meta description`);
  if (attr(html, /<link rel="canonical"[^>]*>/, 'href') !== canonical(page.path)) errors.push(`${where}: canonical is not ${canonical(page.path)}`);
  const h1s = html.match(/<h1[\s>]/g)?.length ?? 0;
  if (h1s !== 1) errors.push(`${where}: has ${h1s} <h1>, needs exactly one`);
  const listed = sitemap.includes(`<loc>${canonical(page.path)}</loc>`);
  if (page.sitemap && !listed) errors.push(`${where}: not in sitemap.xml`);
  if (!page.sitemap && listed) errors.push(`${where}: must not be in sitemap.xml`);
  return errors;
}
