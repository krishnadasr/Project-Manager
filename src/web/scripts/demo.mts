// Shared by shots.mts and clips.mts: the demo workspace (made-up names, no real customer data) and the WebP encoder.
import { readFileSync, readdirSync } from 'node:fs';
import { join } from 'node:path';
import type { APIRequestContext, Page } from '@playwright/test';

export const BASE = process.env['BASE'] ?? 'http://localhost:4300';
const MAIL = process.env['MAIL_DIR'] ?? '';
export const h = { 'X-Requested-With': 'XMLHttpRequest' };
const run = Date.now().toString(36);
const day = (n: number) => new Date(Date.now() + n * 86_400_000).toISOString().slice(0, 10);

/** Newest dev email to `to`, its first link. */
async function link(to: string): Promise<URL> {
  for (let i = 0; i < 200; i++) { // up to a minute; the queue sends at most 10 emails an hour (EmailQueue.PerHour)
    for (const f of readdirSync(MAIL).filter((x) => x.endsWith('.txt')).sort().reverse()) {
      const t = readFileSync(join(MAIL, f), 'utf8');
      if (t.startsWith(`To: ${to}\n`)) return new URL(t.match(/https?:\/\/\S+/)![0]);
    }
    await new Promise((r) => setTimeout(r, 300));
  }
  throw new Error(`no email to ${to}`);
}

export async function json<T = any>(res: Promise<import('@playwright/test').APIResponse>): Promise<T> {
  const r = await res;
  if (!r.ok()) throw new Error(`${r.url()} → ${r.status()} ${await r.text()}`);
  return r.status() === 204 ? (undefined as T) : r.json();
}

/** Signs up a new demo organisation. Sends an email, and the API sends at most 10 an hour. */
export async function signUp(api: APIRequestContext): Promise<void> {
  const email = `demo.${run}@demo.test`;
  await json(api.post('/api/auth/signup', { headers: h, data: { name: 'Alex Demo', email, password: `demo-pass-${run}`, orgName: 'Demo Software Co', acceptTerms: true } }));
  const v = await link(email);
  await json(api.post('/api/auth/verify-email', { headers: h, data: { userId: v.searchParams.get('userId'), token: v.searchParams.get('token') } }));
}

/** A new organisation with a demo workspace; returns its main project. */
export async function seed(api: APIRequestContext): Promise<string> {
  await signUp(api);
  return (await workspace(api)).main;
}

/** A demo workspace: its project ids, and the main project's tickets by title and statuses by name. */
export interface Workspace {
  main: string;
  others: string[];
  tickets: Record<string, { id: string; key: string }>;
  statuses: Record<string, string>;
  sprint: string;
}

/** Puts the demo organisation's earlier projects and logged time away. */
async function clear(api: APIRequestContext): Promise<void> {
  const monday = day(-((new Date().getDay() + 6) % 7));
  for (const e of await json<{ id: string }[]>(api.get(`/api/time/week?start=${monday}`))) await json(api.delete(`/api/time/${e.id}`, { headers: h }));
  for (const p of await json<{ id: string; key: string }[]>(api.get('/api/projects'))) await json(api.post(`/api/projects/${p.id}/archive`, { headers: h, data: { confirmKey: p.key } }));
}

/** Demo workspace: three projects, a running sprint, a blocker, a bug, time this week, a file in the Drive. */
export async function workspace(api: APIRequestContext): Promise<Workspace> {
  await clear(api);
  const me = await json(api.get('/api/auth/me'));
  // Archived projects keep their keys, so each new set takes the next free letter: CKA … CKZ, CKAA …
  const used = new Set((await json<{ key: string }[]>(api.get('/api/projects?archived=true'))).map((p) => p.key));
  const suffix = (n: number): string => (n >= 26 ? suffix(Math.floor(n / 26) - 1) : '') + String.fromCharCode(65 + (n % 26));
  let n = 0;
  while (['CK', 'MB', 'PA'].some((k) => used.has(k + suffix(n)))) n++;
  const letter = suffix(n);

  const project = async (name: string, key: string) =>
    (await json(api.post('/api/projects', { headers: h, data: { template: 'Scrum', name, key, sprintLengthWeeks: 2, estimates: 'PointsAndHours', visibility: 'Org', people: [] } }))).id as string;
  const main = await project('Checkout revamp', `CK${letter}`);
  const others = [await project('Mobile app', `MB${letter}`), await project('Public API', `PA${letter}`)];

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
  const all = await json<{ id: string; key: string; title: string }[]>(api.get(`/api/projects/${main}/tickets`));
  return { main, others, statuses, sprint: sprint.id, tickets: Object.fromEntries(all.map((t) => [t.title, t])) };
}

/** PNG screenshot → WebP, encoded by Chromium (no image tool needed). */
export async function webp(page: Page, png: Buffer): Promise<Buffer> {
  const data = await page.evaluate(async (b64) => {
    const img = await createImageBitmap(await (await fetch(`data:image/png;base64,${b64}`)).blob());
    const c = new OffscreenCanvas(img.width, img.height);
    c.getContext('2d')!.drawImage(img, 0, 0);
    const blob = await c.convertToBlob({ type: 'image/webp', quality: 0.82 });
    return btoa(String.fromCharCode(...new Uint8Array(await blob.arrayBuffer())));
  }, png.toString('base64'));
  return Buffer.from(data, 'base64');
}
