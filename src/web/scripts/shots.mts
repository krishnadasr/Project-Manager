// Marketing images, made from the real app (run by hand, outputs committed; not part of the build):
//  1. Seeds a demo workspace through the API (made-up demo names, no real customer data).
//  2. Screenshots 5 app screens in light and dark → public/shots/<name>-<theme>.webp (WebP encoded by Chromium itself).
//  3. Renders one Open Graph card per registry page → public/og/<path>.png (1200×630).
// Needs: the API with Email:DropFolder (launch config "api-e2e") and `ng serve` on BASE (launch config "web-e2e").
// Run: BASE=http://localhost:4300 MAIL_DIR=<drop folder> node --import ./scripts/ts-resolve.mjs scripts/shots.mts
import { mkdirSync, writeFileSync } from 'node:fs';
import { chromium } from '@playwright/test';
import { BRAND } from '../src/app/core/brand.ts';
import { PAGES } from '../src/app/features/marketing/pages.ts';
import { BASE, seed, webp } from './demo.mts';

const browser = await chromium.launch();
const ctx = await browser.newContext({ baseURL: BASE, viewport: { width: 1280, height: 800 } });
const page = await ctx.newPage();
const main = await seed(page.request);
mkdirSync('public/shots', { recursive: true });
const screens: [string, string][] = [
  ['dashboard', '/app/dashboard'], ['backlog', `/app/projects/${main}/backlog`], ['board', `/app/projects/${main}`],
  ['drive', `/app/projects/${main}/drive`], ['timesheet', '/app/timesheet'],
];
for (const theme of ['light', 'dark']) {
  await page.goto('/app/sign-in');
  await page.evaluate((t) => localStorage.setItem('pm.theme', t), theme);
  for (const [name, url] of screens) {
    await page.goto(url);
    await page.waitForLoadState('networkidle');
    await page.waitForTimeout(600); // card rise animation
    writeFileSync(`public/shots/${name}-${theme}.webp`, await webp(page, await page.screenshot()));
    console.log(`shot ${name}-${theme}`);
  }
}

// Open Graph cards: brand gradient, title, description. Colours mirror src/styles/_tokens.scss (light theme).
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
