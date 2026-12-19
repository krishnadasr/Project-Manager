// Marketing images, made from the real app (run by hand, outputs committed; not part of the build):
//  1. Seeds a demo workspace through the API (made-up demo names, no real customer data).
//  2. Screenshots 5 app screens in light and dark → public/shots/<name>-<theme>.webp (WebP encoded by Chromium itself).
//  3. Renders one Open Graph card per registry page → public/og/<path>.png (1200×630).
// Needs: the API with Email:DropFolder (launch config "api-e2e") and `ng serve` on BASE (launch config "web-e2e").
// Run: BASE=http://localhost:4300 MAIL_DIR=<drop folder> node --import ./scripts/ts-resolve.mjs scripts/shots.mts
import { mkdirSync, readFileSync, readdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { chromium, type APIRequestContext, type Page } from '@playwright/test';
import { BRAND } from '../src/app/core/brand.ts';
import { PAGES } from '../src/app/features/marketing/pages.ts';

const BASE = process.env['BASE'] ?? 'http://localhost:4300';
const MAIL = process.env['MAIL_DIR'] ?? '';
const h = { 'X-Requested-With': 'XMLHttpRequest' };
const run = Date.now().toString(36);
const day = (n: number) => new Date(Date.now() + n * 86_400_000).toISOString().slice(0, 10);

/** Newest dev email to `to`, its first link. */
async function link(to: string): Promise<URL> {
  for (let i = 0; i < 50; i++) {
    for (const f of readdirSync(MAIL).filter((x) => x.endsWith('.txt')).sort().reverse()) {
      const t = readFileSync(join(MAIL, f), 'utf8');
      if (t.startsWith(`To: ${to}\n`)) return new URL(t.match(/https?:\/\/\S+/)![0]);
    }
    await new Promise((r) => setTimeout(r, 300));
  }
  throw new Error(`no email to ${to}`);
}

async function json<T = any>(res: Promise<import('@playwright/test').APIResponse>): Promise<T> {
  const r = await res;
  if (!r.ok()) throw new Error(`${r.url()} → ${r.status()} ${await r.text()}`);
  return r.status() === 204 ? (undefined as T) : r.json();
}

/** Demo workspace: three projects, a running sprint, a blocker, a bug, time this week, a file in the Drive. */
async function seed(api: APIRequestContext): Promise<string> {
  const email = `demo.${run}@demo.test`;
  await json(api.post('/api/auth/signup', { headers: h, data: { name: 'Alex Demo', email, password: `demo-pass-${run}`, orgName: 'Demo Software Co', acceptTerms: true } }));
  const v = await link(email);
  await json(api.post('/api/auth/verify-email', { headers: h, data: { userId: v.searchParams.get('userId'), token: v.searchParams.get('token') } }));
  const me = await json(api.get('/api/auth/me'));

  const project = async (name: string, key: string) =>
    (await json(api.post('/api/projects', { headers: h, data: { template: 'Scrum', name, key, sprintLengthWeeks: 2, estimates: 'PointsAndHours', visibility: 'Org', people: [] } }))).id as string;
  const main = await project('Checkout revamp', `CK${run.slice(-1).toUpperCase().replace(/[^A-Z]/, 'X')}`);
  const others = [await project('Mobile app', `MB${run.slice(-1).toUpperCase().replace(/[^A-Z]/, 'X')}`), await project('Public API', `PA${run.slice(-1).toUpperCase().replace(/[^A-Z]/, 'X')}`)];

  const statuses: Record<string, string> = Object.fromEntries(
    (await json(api.get(`/api/projects/${main}`))).statuses.map((s: { name: string; id: string }) => [s.name, s.id]),
  );
  const titles = [
    ['Card form validation', 3], ['Apple Pay button', 5], ['Order summary redesign', 8], ['Retry failed payments', 5], ['Address autocomplete', 3],
    ['Guest checkout', 8], ['Promo code field', 2], ['Tax calculation by region', 5], ['Receipt email template', 3], ['Checkout analytics events', 2],
  ] as const;
  const tickets: { id: string }[] = [];
  for (const [title, points] of titles) {
    tickets.push(await json(api.post(`/api/projects/${main}/tickets`, { headers: h, data: { type: 'Story', title, points, assigneeUserId: me.userId, priority: 'Medium' } })));
  }
  tickets.push(
    await json(api.post(`/api/projects/${main}/tickets`, {
      headers: h, data: { type: 'Bug', title: 'Total rounds wrong with 3 items', severity: 'Major', priority: 'High', points: 2, assigneeUserId: me.userId, steps: 'Add 3 items at 9.99', expected: '29.97', actual: '29.96' },
    })),
  );
  for (const p of others) {
    for (const t of ['Push notifications', 'Offline cart', 'Rate limits', 'Webhooks']) {
      await json(api.post(`/api/projects/${p}/tickets`, { headers: h, data: { type: 'Task', title: t, points: 3 } }));
    }
  }

  const sprint = await json(api.post(`/api/projects/${main}/sprints`, { headers: h, data: { name: 'Sprint 1', goal: 'Ship guest checkout', startDate: day(-5), endDate: day(9) } }));
  for (const t of tickets.slice(0, 8)) await json(api.patch(`/api/tickets/${t.id}`, { headers: h, data: { sprintId: sprint.id } }));
  await json(api.post(`/api/projects/${main}/sprints/${sprint.id}/start`, { headers: h, data: {} }));
  const moves: [number, string][] = [[0, 'Done'], [1, 'Done'], [2, 'In review'], [3, 'In progress'], [4, 'Ready for QA'], [5, 'In progress']];
  for (const [i, s] of moves) if (statuses[s]) await json(api.patch(`/api/tickets/${tickets[i].id}`, { headers: h, data: { statusId: statuses[s] } }));
  await json(api.patch(`/api/tickets/${tickets[6].id}`, { headers: h, data: { blockedReason: 'Waiting for the payment provider sandbox keys' } }));

  for (const [i, d, m] of [[2, -3, 120], [2, -2, 90], [3, -2, 180], [3, -1, 60], [5, -1, 150], [10, 0, 45]] as const) {
    await json(api.post(`/api/tickets/${tickets[i].id}/time`, { headers: h, data: { minutes: m, day: day(d), note: 'Work' } }));
  }

  // One image in the Drive (upload link → PUT to blob storage → confirm), so the Drive screen is not empty.
  await json(api.post(`/api/projects/${main}/drive/folders`, { headers: h, data: { name: 'Specs' } }));
  const png = Buffer.from(readFileSync('public/icons/icon-512x512.png'));
  const up = await json(api.post(`/api/projects/${main}/drive/uploads`, { headers: h, data: { name: 'checkout-flow.png', size: png.length } }));
  const put = await fetch(up.uploadUrl, { method: 'PUT', headers: { 'x-ms-blob-type': 'BlockBlob', 'Content-Type': 'image/png' }, body: png });
  if (put.ok) await json(api.post(`/api/projects/${main}/drive/files/${up.id ?? up.fileId}/confirm`, { headers: h, data: {} }));
  else console.warn(`Drive upload skipped (blob storage answered ${put.status})`);
  return main;
}

/** PNG screenshot → WebP, encoded by Chromium (no image tool needed). */
async function webp(page: Page, png: Buffer): Promise<Buffer> {
  const data = await page.evaluate(async (b64) => {
    const img = await createImageBitmap(await (await fetch(`data:image/png;base64,${b64}`)).blob());
    const c = new OffscreenCanvas(img.width, img.height);
    c.getContext('2d')!.drawImage(img, 0, 0);
    const blob = await c.convertToBlob({ type: 'image/webp', quality: 0.82 });
    return btoa(String.fromCharCode(...new Uint8Array(await blob.arrayBuffer())));
  }, png.toString('base64'));
  return Buffer.from(data, 'base64');
}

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
