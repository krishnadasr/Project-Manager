// Short silent feature clips, recorded from the real app with demo data (run by hand, outputs committed; not part of the build):
//   public/clips/<name>-<size>-<theme>.webm (VP9) and its first frame, .webp, as the still image.
// Uses the ffmpeg that comes with Playwright (npx playwright install ffmpeg); no other tool needed.
// Needs the same servers as shots.mts.
// Run: BASE=http://localhost:4300 MAIL_DIR=<drop folder> node --import ./scripts/ts-resolve.mjs scripts/clips.mts
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { mkdirSync, readdirSync, statSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { chromium, type APIRequestContext, type Locator, type Page } from '@playwright/test';
import { BASE, h, json, seed, webp } from './demo.mts';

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

/** Moves the pointer smoothly to an element, then clicks it. */
async function tap(page: Page, el: Locator): Promise<void> {
  const b = (await el.boundingBox())!;
  await page.mouse.move(b.x + b.width / 2, b.y + b.height / 2, { steps: page.viewportSize()!.width < 768 ? 12 : 24 });
  await page.waitForTimeout(180);
  await page.mouse.down();
  await page.waitForTimeout(90);
  await page.mouse.up();
}

/** Scrolls smoothly until the element is at the given place. */
async function glide(page: Page, el: Locator, block: ScrollLogicalPosition): Promise<void> {
  await el.evaluate((e, b) => e.scrollIntoView({ behavior: 'smooth', block: b }), block);
  await page.waitForTimeout(650);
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

/** Test cases for the QA clip; returns a function that starts a fresh run. */
async function seedQa(api: APIRequestContext, project: string): Promise<() => Promise<string>> {
  const qa = `/api/projects/${project}/qa`;
  const tickets = await json<{ id: string; title: string }[]>(api.get(`/api/projects/${project}/tickets`));
  const cases = [
    ['Apply a promo code', 'Promo code field', 'Add an item to the cart|Enter the code SAVE10', '10% is taken off the total'],
    ['Cart total with 3 items', 'Order summary redesign', 'Add 3 items at $9.99|Open the order summary', 'Total shows $29.97'],
    ['Pay with a saved card', 'Card form validation', 'Open the cart|Pay with the saved card', 'The order is confirmed'],
  ];
  for (const [title, story, steps, expected] of cases) {
    const storyIds = tickets.filter((t) => t.title === story).map((t) => t.id);
    await json(api.post(`${qa}/cases`, { headers: h, data: { title, steps: steps.split('|'), expected, priority: 'High', tags: [], storyIds } }));
  }
  return async () => (await json(api.post(`${qa}/runs`, { headers: h, data: { name: 'Release 1.4 smoke test', environment: 'Staging', suiteIds: [], tags: [] } }))).id;
}

/** QA: pass one case, fail the next with a note, turn it into a bug that has the steps filled in. */
async function playQa(page: Page, phone: boolean): Promise<void> {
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
}

mkdirSync(OUT, { recursive: true });
const browser = await chromium.launch();
const setup = await browser.newContext({ baseURL: BASE });
const main = await seed(setup.request);
const newRun = await seedQa(setup.request, main);
const storageState = await setup.storageState();
for (const [size, options] of Object.entries(SIZES)) {
  // Without the flag a screencast ignores deviceScaleFactor, and the phone clip comes out blurry.
  const sized = await chromium.launch({ args: [`--force-device-scale-factor=${options.deviceScaleFactor}`] });
  for (const theme of ['light', 'dark'] as const) {
    const ctx = await sized.newContext({ baseURL: BASE, storageState, ...options });
    await ctx.addInitScript((t) => localStorage.setItem('pm.theme', t), theme);
    await ctx.addInitScript(addPointer);
    const page = await ctx.newPage();
    await page.goto(`/app/projects/${main}/qa/runs/${await newRun()}`);
    await page.waitForLoadState('networkidle');
    await page.waitForTimeout(700); // card rise animation
    await record(page, `qa-${size}-${theme}`, () => playQa(page, size === 'phone'));
    await ctx.close();
  }
  await sized.close();
}
await browser.close();
