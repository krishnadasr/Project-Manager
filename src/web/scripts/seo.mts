// After `ng build`: writes sitemap.xml and robots.txt from the page registry, then checks every prerendered page
// (title, description, canonical, one H1, in the sitemap). Any problem fails the build.
// Run: npm run check:pages (after ng build; `npm run build` does both)
import { readFileSync, writeFileSync } from 'node:fs';
import { LEGAL_PLACEHOLDERS } from '../src/app/features/marketing/legal.config.ts';
import { PAGES } from '../src/app/features/marketing/pages.ts';
import { checkPage, robotsTxt, sitemapXml } from '../src/app/features/marketing/seo-files.ts';

const out = 'dist/web/browser';
const sitemap = sitemapXml();
writeFileSync(`${out}/sitemap.xml`, sitemap);
writeFileSync(`${out}/robots.txt`, robotsTxt());

const errors = PAGES.flatMap((p) => {
  const file = `${out}/${p.path ? `${p.path}/` : ''}index.html`;
  try {
    return checkPage(readFileSync(file, 'utf8'), p, sitemap);
  } catch {
    return [`/${p.path}: not prerendered (${file} missing)`];
  }
});
if (errors.length) {
  console.error(`Page check failed:\n  ${errors.join('\n  ')}`);
  process.exit(1);
}
// Listed, not failing: the beta ships with placeholders and the draft banner; fill them before paid launch.
if (LEGAL_PLACEHOLDERS.length) console.warn(`Legal [PLACEHOLDER]s left in legal.config.ts: ${LEGAL_PLACEHOLDERS.join(', ')}`);
console.log(`Page check: ${PAGES.length} pages ok; sitemap.xml and robots.txt written.`);
