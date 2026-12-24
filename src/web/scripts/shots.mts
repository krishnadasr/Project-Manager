// Open Graph cards, one per registry page → public/og/<path>.png (1200×630). Run by hand, outputs committed; not part of the build.
// Run: node --import ./scripts/ts-resolve.mjs scripts/shots.mts
import { mkdirSync, writeFileSync } from 'node:fs';
import { chromium } from '@playwright/test';
import { BRAND } from '../src/app/core/brand.ts';
import { PAGES } from '../src/app/features/marketing/pages.ts';

const browser = await chromium.launch();

// Brand gradient, title, description. Colours mirror src/styles/_tokens.scss (light theme).
mkdirSync('public/og', { recursive: true });
const og = await browser.newPage({ viewport: { width: 1200, height: 630 } });
const esc = (s: string) => s.replace(/&/g, '&amp;').replace(/</g, '&lt;');
for (const p of PAGES) {
  await og.setContent(`<body style="margin:0;width:1200px;height:630px;display:flex;flex-direction:column;justify-content:center;gap:28px;padding:0 90px;box-sizing:border-box;
    font-family:Inter,'Segoe UI',system-ui,sans-serif;background:radial-gradient(700px circle at 0 0,#A9BCDD,transparent 60%),radial-gradient(600px circle at 100% 100%,#EBD9B8,transparent 60%),#FAF6EF;color:#0F1B33">
    <div style="display:flex;align-items:center;gap:16px;font-size:30px;font-weight:700"><span style="width:48px;height:48px;border-radius:14px;background:linear-gradient(135deg,#1B2F5C,#C9A36B)"></span>${esc(BRAND.name)}</div>
    <div style="font-size:60px;font-weight:700;letter-spacing:-0.02em;line-height:1.1">${esc(p.title.split(' · ')[0])}</div>
    <div style="font-size:28px;color:#55607A;line-height:1.35">${esc(p.description)}</div></body>`);
  writeFileSync(`public/og/${p.path.replace(/\//g, '-') || 'home'}.png`, await og.screenshot());
}
console.log(`og: ${PAGES.length} cards`);
await browser.close();
