// After `ng build`: every inline <script> in index.html must have its hash in the CSP of staticwebapp.config.json,
// or the browser blocks it (the pre-paint theme/glass script). Run in CI after the build.
import { createHash } from 'node:crypto';
import { readFileSync } from 'node:fs';

const html = readFileSync('dist/web/browser/index.html', 'utf8');
const csp = JSON.parse(readFileSync('dist/web/browser/staticwebapp.config.json', 'utf8')).globalHeaders['Content-Security-Policy'];
const missing = [...html.matchAll(/<script>([\s\S]*?)<\/script>/g)]
  .map((m) => `'sha256-${createHash('sha256').update(m[1]).digest('base64')}'`)
  .filter((h) => !csp.includes(h));
if (missing.length) {
  console.error(`CSP is missing inline script hashes (update public/staticwebapp.config.json): ${missing.join(' ')}`);
  process.exit(1);
}
console.log('CSP covers every inline script.');
