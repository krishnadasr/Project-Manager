// Short silent feature clips, recorded from the real app with demo data (run by hand, outputs committed; not part of the build):
//   public/clips/<name>-<size>-<theme>.webm (VP9) and its first frame, .webp, as the still image.
// Uses the ffmpeg that comes with Playwright (npx playwright install ffmpeg); no other tool needed.
// Needs: the API with Email:DropFolder (launch config "api-e2e") and `ng serve` on BASE (launch config "web-e2e").
// Run: BASE=http://localhost:4300 MAIL_DIR=<drop folder> STATE=<file> node --import ./scripts/ts-resolve.mjs scripts/clips.mts [name…]
// STATE keeps the demo sign-in between runs; without it every run signs up a new organisation (at most 10 emails an hour).
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { existsSync, mkdirSync, readdirSync, statSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { chromium, type APIRequestContext, type Browser, type Locator, type Page } from '@playwright/test';
import { BASE, h, json, signUp, webp, workspace, type Workspace } from './demo.mts';

const FPS = 30;
const OUT = 'public/clips';
const SIZES = {
  wide: { viewport: { width: 1280, height: 800 }, deviceScaleFactor: 1 },
  phone: { viewport: { width: 390, height: 640 }, deviceScaleFactor: 2, hasTouch: true, isMobile: true },
} as const;

const browsers = join(chromium.executablePath(), '../../..');
const ffmpegDir = join(browsers, readdirSync(browsers).filter((d) => d.startsWith('ffmpeg-')).sort().at(-1)!);
const FFMPEG = join(ffmpegDir, readdirSync(ffmpegDir).find((f) => f.startsWith('ffmpeg'))!);

/** Draws a pointer (headless recordings have none) in the top layer, so it stays above dialogs. */
function addPointer(): void {
  addEventListener('DOMContentLoaded', () => {
    const dot = document.createElement('div');
    dot.popover = 'manual';
    dot.style.cssText =
      'position:fixed;inset:auto;margin:0;left:0;top:0;width:22px;height:22px;padding:0;border:2px solid #fff;border-radius:50%;background:rgba(27,47,92,.55);box-shadow:0 1px 6px rgba(0,0,0,.45);pointer-events:none;translate:-50% -50%;transition:scale .15s;overflow:hidden';
    document.body.append(dot);
    const top = () => (dot.matches(':popover-open') && dot.hidePopover(), dot.showPopover());
    addEventListener('mousemove', (e) => ((dot.style.left = `${e.clientX}px`), (dot.style.top = `${e.clientY}px`), top()), true);
    addEventListener('mousedown', () => (dot.style.scale = '.65'), true);
    addEventListener('mouseup', () => (dot.style.scale = '1'), true);
  });
}

/** Where an element is, once it has stopped moving (smooth scrolling, dialogs sliding in). */
async function settled(page: Page, el: Locator) {
  await el.waitFor();
  for (let last = await el.boundingBox(); ; ) {
    await page.waitForTimeout(90);
    const now = await el.boundingBox();
    if (now && last && now.x === last.x && now.y === last.y) return now;
    last = now;
  }
}

/** Moves the pointer smoothly to an element, then clicks it. */
async function tap(page: Page, el: Locator): Promise<void> {
  const b = await settled(page, el);
  await page.mouse.move(b.x + b.width / 2, b.y + b.height / 2, { steps: page.viewportSize()!.width < 768 ? 12 : 24 });
  await page.waitForTimeout(180);
  await page.mouse.down();
  await page.waitForTimeout(90);
  await page.mouse.up();
}

/** Scrolls smoothly until the element is at the given place. */
async function glide(page: Page, el: Locator, block: ScrollLogicalPosition): Promise<void> {
  await el.evaluate((e, b) => e.scrollIntoView({ behavior: 'smooth', block: b }), block);
  await settled(page, el);
  await page.waitForTimeout(250);
}

/** Records what `play` does, at a steady frame rate. */
async function record(page: Page, name: string, play: () => Promise<void>): Promise<void> {
  const cdp = await page.context().newCDPSession(page);
  const frames: { at: number; jpg: Buffer }[] = [];
  cdp.on('Page.screencastFrame', (f) => {
    frames.push({ at: f.metadata.timestamp!, jpg: Buffer.from(f.data, 'base64') });
    void cdp.send('Page.screencastFrameAck', { sessionId: f.sessionId });
  });
  const first = await page.screenshot();
  await cdp.send('Page.startScreencast', { format: 'jpeg', quality: 96 });
  await page.waitForTimeout(700);
  await play();
  const end = Date.now() / 1000;
  await cdp.send('Page.stopScreencast');

  const file = `${OUT}/${name}.webm`;
  const ff = spawn(FFMPEG, ['-y', '-loglevel', 'error', '-f', 'image2pipe', '-c:v', 'mjpeg', '-framerate', `${FPS}`, '-i', 'pipe:0', '-c:v', 'libvpx-vp9', '-crf', '38', '-b:v', '0', '-deadline', 'good', '-cpu-used', '2', '-row-mt', '1', '-g', '300', '-pix_fmt', 'yuv420p', '-an', file], { stdio: ['pipe', 'inherit', 'inherit'] });
  const start = frames[0].at;
  let i = 0;
  for (let t = start; t < end; t += 1 / FPS) {
    while (i + 1 < frames.length && frames[i + 1].at <= t) i++;
    if (!ff.stdin.write(frames[i].jpg)) await once(ff.stdin, 'drain');
  }
  ff.stdin.end();
  const [code] = await once(ff, 'close');
  if (code) throw new Error(`ffmpeg failed for ${name}`);
  writeFileSync(`${OUT}/${name}.webp`, await webp(page, first));
  console.log(`clip ${name}: ${(end - start).toFixed(1)} s, ${frames.length} frames, ${Math.round(statSync(file).size / 1024)} KB`);
}

interface ClipScript {
  /** Adds what this clip needs to a fresh demo workspace; returns the page to open. */
  prepare(api: APIRequestContext, w: Workspace, browser: Browser): Promise<string>;
  /** What happens in the clip. */
  play(page: Page, phone: boolean): Promise<void>;
}

/** Opens a page from the main menu (phones: the More page). */
async function menu(page: Page, name: string, phone: boolean): Promise<void> {
  if (phone) {
    await tap(page, page.getByRole('link', { name: 'More pages' }));
    await page.getByRole('heading', { name: 'More' }).waitFor();
  }
  const link = page.getByRole('link', { name, exact: true }).filter({ visible: true }).first();
  if (phone) await glide(page, link, 'center');
  await tap(page, link);
}

/** A made-up product screen, so the Drive has something to preview. */
async function picture(browser: Browser, title: string, rows: string[], button: string, tone: string): Promise<Buffer> {
  const page = await browser.newPage({ viewport: { width: 960, height: 600 } });
  await page.setContent(`<body style="margin:0;height:600px;display:grid;place-items:center;background:linear-gradient(135deg,#dfe7f5,#f6ead6);font:22px 'Segoe UI',system-ui,sans-serif;color:#0f1b33">
    <div style="width:520px;padding:36px;border-radius:24px;background:#fff;box-shadow:0 20px 60px rgba(15,27,51,.18)"><b style="font-size:34px">${title}</b>
    ${rows.map((x) => `<div style="display:flex;justify-content:space-between;margin-top:22px;padding-bottom:14px;border-bottom:1px solid #e3e6ee"><span>${x.split('|')[0]}</span><b>${x.split('|')[1]}</b></div>`).join('')}
    <div style="margin-top:30px;padding:16px;border-radius:14px;background:${tone};color:#fff;text-align:center;font-weight:600">${button}</div></div></body>`);
  const png = await page.screenshot();
  await page.close();
  return png;
}

const CLIPS: Record<string, ClipScript> = {
  /** Dashboard: open one project and see what pulls its health score down. */
  dashboard: {
    async prepare(api, w) {
      await json(api.post('/api/org/setup/close', { headers: h, data: {} }));
      const move = (title: string, status: string) => json(api.patch(`/api/tickets/${w.tickets[title].id}`, { headers: h, data: { statusId: w.statuses[status] } }));
      for (const t of ['Order summary redesign', 'Address autocomplete']) await move(t, 'Done');
      await move('Card form validation', 'Reopened');
      for (const t of ['Receipt email template', 'Checkout analytics events', 'Total rounds wrong with 3 items']) await json(api.patch(`/api/tickets/${w.tickets[t].id}`, { headers: h, data: { sprintId: w.sprint } }));
      // Background jobs count the reopened ticket and the added scope, then store the score for the portfolio: wait for both.
      const ready = async () => {
        const health = await json<{ score: number; lines: unknown[] }>(api.get(`/api/projects/${w.main}/health`));
        const { projectRows } = await json<{ projectRows: { id: string; health: number }[] }>(api.get('/api/dashboard'));
        return health.lines.length === 3 && projectRows.find((p) => p.id === w.main)?.health === health.score;
      };
      for (let i = 0; !(await ready()); i++) {
        if (i === 60) throw new Error('the dashboard still shows an old health score');
        await new Promise((ok) => setTimeout(ok, 500));
      }
      return '/app/dashboard';
    },
    async play(page, phone) {
      const projects = page.getByRole('heading', { name: 'Projects', exact: true });
      if (phone) await glide(page, projects, 'center');
      await page.waitForTimeout(900);
      if (phone) await glide(page, page.getByRole('tablist', { name: 'Scope' }), 'center');
      await tap(page, page.getByRole('tab', { name: 'Project', exact: true }));
      const health = page.getByRole('heading', { name: 'Project health' });
      await health.waitFor();
      await page.waitForTimeout(700);
      await glide(page, health, phone ? 'center' : 'nearest');
      await page.waitForTimeout(1500);
      await tap(page, page.locator('app-health-card').getByRole('link').first());
      await page.waitForLoadState('networkidle');
      await page.waitForTimeout(2200);
    },
  },

  /** Board: move a ticket along (desktop: drag it from review to QA), then open the blocked one to read why. */
  board: {
    prepare: async (_api, w) => `/app/projects/${w.main}?view=board&lanes=none`,
    async play(page, phone) {
      const card = (title: string) => page.locator('.tcard').filter({ hasText: title });
      const qa = page.getByRole('region', { name: 'Ready for QA', exact: true });
      if (phone) {
        const chips = page.getByRole('tablist', { name: 'Columns' });
        const ticket = card('Tax calculation by region');
        await glide(page, ticket, 'center');
        await tap(page, ticket.getByRole('button', { name: /^Move/ }));
        await tap(page, page.getByRole('menuitem', { name: 'In progress' }));
        await chips.getByRole('tab', { name: 'In progress 3' }).waitFor();
        await page.waitForTimeout(900);
        await glide(page, chips.getByRole('tab', { name: 'In QA' }), 'nearest');
        await page.waitForTimeout(700);
      } else {
        await qa.evaluate((e) => e.scrollIntoView({ behavior: 'smooth', block: 'nearest', inline: 'center' }));
        const ticket = card('Order summary redesign');
        const from = await settled(page, ticket);
        const to = await settled(page, qa);
        await page.mouse.move(from.x + 90, from.y + 16, { steps: 24 });
        await page.waitForTimeout(200);
        await page.mouse.down();
        await page.mouse.move(to.x + 100, to.y + 70, { steps: 40 });
        await page.waitForTimeout(250);
        await page.mouse.up();
        await qa.locator('.tcard').filter({ hasText: 'Order summary redesign' }).waitFor();
        await page.waitForTimeout(1000);
      }
      const blocked = card('Promo code field').getByRole('button', { name: 'Promo code field' });
      await glide(page, blocked, phone ? 'nearest' : 'center');
      await tap(page, blocked);
      const why = page.getByRole('region', { name: 'Blocked', exact: true });
      await settled(page, why);
      await page.waitForTimeout(400);
      await glide(page, why, 'center');
      await page.waitForTimeout(2000);
    },
  },

  /** Sprints: move two tickets from the backlog into the next sprint, then start it. */
  sprints: {
    async prepare(api, w) {
      const project = w.others[0];
      const me = await json(api.get('/api/auth/me'));
      const add = async (title: string, points: number, done = false) => {
        const t = await json(api.post(`/api/projects/${project}/tickets`, { headers: h, data: { type: 'Story', title, points, assigneeUserId: me.userId, priority: 'Medium' } }));
        return { id: t.id as string, done };
      };
      const statuses = (await json(api.get(`/api/projects/${project}`))).statuses as { id: string; name: string }[];
      const sprints = `/api/projects/${project}/sprints`;
      const at = (n: number) => new Date(Date.now() + n * 86_400_000).toISOString().slice(0, 10);
      const into = (id: string, sprintId: string) => json(api.patch(`/api/tickets/${id}`, { headers: h, data: { sprintId } }));
      // The last sprint, finished: its points give the capacity of the next one.
      const last = await json(api.post(sprints, { headers: h, data: { name: 'Sprint 1', goal: '', startDate: at(-14), endDate: at(-1) } }));
      const finished = [await add('Sign in with a passkey', 8), await add('Dark theme', 5)];
      for (const t of finished) await into(t.id, last.id);
      await json(api.post(`${sprints}/${last.id}/start`, { headers: h, data: {} }));
      for (const t of finished) await json(api.patch(`/api/tickets/${t.id}`, { headers: h, data: { statusId: statuses.find((s) => s.name === 'Done')!.id } }));
      await json(api.post(`${sprints}/${last.id}/complete`, { headers: h, data: { carryOver: 'Backlog' } }));
      const next = await json(api.post(sprints, { headers: h, data: { name: 'Sprint 2', goal: 'Shop without a connection', startDate: at(0), endDate: at(13) } }));
      await into((await add('Save the cart on the device', 5)).id, next.id);
      return `/app/projects/${project}/backlog`;
    },
    async play(page, phone) {
      const sprint = page.getByRole('region', { name: 'Sprint 2' });
      const row = (title: string) => page.getByRole('region', { name: 'Backlog', exact: true }).locator('.row').filter({ hasText: title });
      for (const title of ['Offline cart', 'Push notifications']) {
        const more = row(title).getByRole('button', { name: /^Move/ });
        if (phone) await glide(page, more, 'center');
        await tap(page, more);
        await tap(page, page.getByRole('menuitem', { name: 'Sprint 2' }));
        await sprint.getByText(title).waitFor();
        await page.waitForTimeout(700);
      }
      const start = sprint.getByRole('button', { name: 'Start sprint' });
      if (phone) await glide(page, start, 'center');
      await tap(page, start);
      await page.locator('app-burndown').waitFor();
      await page.waitForTimeout(500);
      if (phone) await glide(page, page.locator('app-burndown'), 'center');
      await page.waitForTimeout(2200);
    },
  },

  /** QA: pass one case, fail the next with a note, turn it into a bug that has the steps filled in. */
  qa: {
    async prepare(api, w) {
      const qa = `/api/projects/${w.main}/qa`;
      const cases = [
        ['Apply a promo code', 'Promo code field', 'Add an item to the cart|Enter the code SAVE10', '10% is taken off the total'],
        ['Cart total with 3 items', 'Order summary redesign', 'Add 3 items at $9.99|Open the order summary', 'Total shows $29.97'],
        ['Pay with a saved card', 'Card form validation', 'Open the cart|Pay with the saved card', 'The order is confirmed'],
      ];
      for (const [title, story, steps, expected] of cases) {
        await json(api.post(`${qa}/cases`, { headers: h, data: { title, steps: steps.split('|'), expected, priority: 'High', tags: [], storyIds: [w.tickets[story].id] } }));
      }
      const run = await json(api.post(`${qa}/runs`, { headers: h, data: { name: 'Release 1.4 smoke test', environment: 'Staging', suiteIds: [], tags: [] } }));
      return `/app/projects/${w.main}/qa/runs/${run.id}`;
    },
    async play(page: Page, phone: boolean): Promise<void> {
      const item = (title: string) => page.getByRole('region', { name: title });
      const [ok, bad] = [item('Apply a promo code'), item('Cart total with 3 items')];
      if (phone) await glide(page, ok, 'start');
      await tap(page, ok.getByRole('button', { name: 'Pass', exact: true }));
      await bad.getByLabel('Note').waitFor();
      await page.waitForTimeout(500);
      if (phone) await glide(page, bad, 'center');
      await tap(page, bad.getByLabel('Note'));
      await page.keyboard.type('Total shows $29.96', { delay: 45 });
      await page.waitForTimeout(250);
      await tap(page, bad.getByRole('button', { name: 'Fail', exact: true }));
      const bug = bad.getByRole('button', { name: 'Create bug' });
      await bug.waitFor();
      await page.waitForTimeout(500);
      await glide(page, bug, 'center');
      await tap(page, bug);
      const steps = page.getByRole('dialog').getByLabel(/steps/i).first();
      await steps.waitFor();
      await page.waitForTimeout(1100);
      await glide(page, steps, 'start');
      await page.waitForTimeout(1700);
    },
  },

  /** Drive: open a folder, look at a file, see which tickets use it. */
  drive: {
    async prepare(api, w, browser) {
      const drive = `/api/projects/${w.main}/drive`;
      const { folders, files } = await json<{ folders: { id: string; name: string }[]; files: { id: string }[] }>(api.get(drive));
      for (const f of files) await json(api.delete(`${drive}/files/${f.id}`, { headers: h }));
      const upload = async (name: string, body: Buffer, type: string, folderId: string | null) => {
        const up = await json(api.post(`${drive}/uploads`, { headers: h, data: { name, size: body.length, folderId } }));
        const put = await fetch(up.uploadUrl, { method: 'PUT', headers: { 'x-ms-blob-type': 'BlockBlob', 'Content-Type': type }, body: new Uint8Array(body) });
        if (!put.ok) throw new Error(`blob storage answered ${put.status}`);
        await json(api.post(`${drive}/files/${up.fileId}/confirm`, { headers: h, data: {} }));
        return up.fileId as string;
      };
      const specs = folders.find((f) => f.name === 'Specs')!.id;
      await upload('release-notes.txt', Buffer.from('Checkout revamp\n\n- Guest checkout\n- Promo codes\n'), 'text/plain', null);
      await upload('payment-failed.png', await picture(browser, 'Payment failed', ['Card|•••• 4242', 'Reason|Card expired'], 'Try another card', '#b42318'), 'image/png', specs);
      await upload('order-confirmed.png', await picture(browser, 'Thank you!', ['Order|#1042', 'Arrives|Friday'], 'Track the order', '#15803d'), 'image/png', specs);
      const summary = await upload('order-summary.png', await picture(browser, 'Order summary', ['3 items|$29.97', 'Shipping|$4.00', 'Total|$33.97'], 'Pay now', '#1b2f5c'), 'image/png', specs);
      for (const t of ['Order summary redesign', 'Guest checkout']) await json(api.post(`/api/projects/${w.main}/tickets/${w.tickets[t].id}/attachments/from-drive`, { headers: h, data: { fileId: summary } }));
      return `/app/projects/${w.main}/drive`;
    },
    async play(page, phone) {
      await tap(page, page.getByRole('navigation', { name: 'Folders' }).getByRole('button', { name: 'Specs' }));
      await page.waitForTimeout(600);
      const grid = page.getByRole('tab', { name: 'Grid' });
      if (phone) await glide(page, grid, 'center');
      await tap(page, grid);
      await page.waitForTimeout(700);
      const file = page.getByRole('button', { name: /order-summary\.png/ });
      if (phone) await glide(page, file, 'center');
      await tap(page, file);
      const details = page.getByRole('complementary', { name: 'File details' });
      await details.waitFor();
      await page.waitForTimeout(600);
      if (phone) await glide(page, details, 'start');
      await page.waitForTimeout(700);
      const used = details.getByRole('link', { name: /Order summary redesign/ });
      const b = await settled(page, used);
      await page.mouse.move(b.x + b.width / 2, b.y + b.height / 2, { steps: phone ? 12 : 24 });
      await page.waitForTimeout(1900);
    },
  },

  /** Time: log time on a ticket, then see it on the week's timesheet. */
  time: {
    prepare: async (_api, w) => `/app/tickets/${w.tickets['Retry failed payments'].key}`,
    async play(page, phone) {
      const duration = page.getByLabel('Duration');
      await glide(page, duration, 'center');
      await tap(page, duration);
      await page.keyboard.type('1h 30m', { delay: 70 });
      const note = page.getByLabel('Note', { exact: true });
      await tap(page, note);
      await page.keyboard.type('Retry after a card timeout', { delay: 40 });
      await tap(page, page.getByRole('button', { name: 'Log time' }));
      await page.getByText('Retry after a card timeout').waitFor();
      await page.waitForTimeout(1100);
      await menu(page, 'Timesheet', phone);
      await page.getByRole('heading', { name: 'Timesheet' }).waitFor();
      await page.waitForTimeout(2400);
    },
  },
};

mkdirSync(OUT, { recursive: true });
const STATE = process.env['STATE'];
const wanted = process.argv.slice(2);
const browser = await chromium.launch();
const setup = await browser.newContext({ baseURL: BASE, storageState: STATE && existsSync(STATE) ? STATE : undefined });
if (!(STATE && existsSync(STATE))) await signUp(setup.request);
const storageState = await setup.storageState({ path: STATE });
for (const [size, options] of Object.entries(SIZES)) {
  // Without the flag a screencast ignores deviceScaleFactor, and the phone clip comes out blurry.
  const sized = await chromium.launch({ args: [`--force-device-scale-factor=${options.deviceScaleFactor}`] });
  for (const [name, clip] of Object.entries(CLIPS)) {
    if (wanted.length && !wanted.includes(name)) continue;
    for (const theme of ['light', 'dark'] as const) {
      const url = await clip.prepare(setup.request, await workspace(setup.request), browser);
      const ctx = await sized.newContext({ baseURL: BASE, storageState, ...options });
      await ctx.addInitScript((t) => localStorage.setItem('pm.theme', t), theme);
      await ctx.addInitScript(addPointer);
      const page = await ctx.newPage();
      await page.goto(url);
      await page.waitForLoadState('networkidle');
      await page.waitForTimeout(700); // card rise animation
      await record(page, `${name}-${size}-${theme}`, () => clip.play(page, size === 'phone'));
      await ctx.close();
    }
  }
  await sized.close();
}
await browser.close();
