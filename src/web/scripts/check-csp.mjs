// After `ng build`: every inline script in every built page (index.csr.html, the prerendered marketing pages) must have
// its hash in the CSP of staticwebapp.config.json, or the browser blocks it (pre-paint theme/glass/consent script,
// the critical-CSS loader). Run in CI after the build.
import { createHash } from 'node:crypto';
import { readFileSync, readdirSync } from 'node:fs';

const root = 'dist/web/browser';
const csp = JSON.parse(readFileSync(`${root}/staticwebapp.config.json`, 'utf8')).globalHeaders['Content-Security-Policy'];
const pages = readdirSync(root, { recursive: true }).filter((f) => String(f).endsWith('.html'));
const missing = new Set();
for (const page of pages) {
  const html = readFileSync(`${root}/${page}`, 'utf8');
  // Executable inline scripts: no src, and no type or a JavaScript type (JSON-LD and ng-state are data, not run).
  for (const m of html.matchAll(/<script((?:(?!src=)[^>])*)>([\s\S]*?)<\/script>/g)) {
    if (/type="(?!text\/javascript|module)/.test(m[1])) continue;
    const hash = `'sha256-${createHash('sha256').update(m[2]).digest('base64')}'`;
    if (!csp.includes(hash)) missing.add(`${hash} (${page})`);
  }
}
if (missing.size) {
  console.error(`CSP is missing inline script hashes (update public/staticwebapp.config.json):\n  ${[...missing].join('\n  ')}`);
  process.exit(1);
}
console.log(`CSP covers every inline script in ${pages.length} pages.`);
