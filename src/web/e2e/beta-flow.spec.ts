import { expect, test } from '@playwright/test';
import { lastLink } from './mail';

// Generated per run; test-only accounts in the local dev database.
const run = Date.now().toString(36);
const owner = { name: 'Erin Owner', email: `erin.${run}@e2e.test` };
const dev = { name: 'Dana Dev', email: `dana.${run}@e2e.test` };
const password = `e2e-pass-${run}-ok`;
const key = `E${run.slice(-3).toUpperCase().replace(/[^A-Z]/g, 'X')}`;

// The API's auth rate limit (10/min per IP) trips after two runs in a minute: run the E2E API with RateLimits__Auth__PermitPerMinute raised.
/** The SPA's dev server proxies /api, so links from emails are rebased onto the test's base URL. */
const local = (link: string, base: string) => new URL(new URL(link).pathname + new URL(link).search, base).toString();

test('sign up → project → ticket → move → mention → notification', async ({ page, browser, baseURL }, info) => {
  test.skip(info.project.name !== 'chromium' && !!process.env['E2E_CHROMIUM_ONLY']);
  const email = (s: string) => s.replace('@', `.${info.project.name}@`);
  const o = { ...owner, email: email(owner.email) };
  const d = { ...dev, email: email(dev.email) };

  // Sign up and verify.
  await page.goto('/app/sign-up');
  await page.getByLabel('Full name').fill(o.name);
  await page.getByLabel('Work email').fill(o.email);
  await page.getByPlaceholder('At least 12 characters').fill(password);
  await page.getByLabel('Organization name').fill(`E2E ${run}`);
  await page.getByLabel('I agree').check();
  await page.getByRole('button', { name: 'Create account' }).click();
  await page.goto(local(await lastLink(o.email), baseURL!));
  await expect(page).toHaveURL(/\/welcome/); // a new owner starts in the setup steps (FR-13.2)

  // Create a project.
  await page.goto('/app/projects/new');
  await page.getByLabel('Project name').fill('E2E app');
  await page.getByLabel(/^Key/).fill(key);
  await page.getByRole('button', { name: 'Create project' }).click();
  await expect(page).toHaveURL(/\/projects\/[0-9a-f-]+/);
  const projectId = page.url().split('/app/projects/')[1].split(/[?#]/)[0];

  // Invite a developer and add them to the project (API glue; the invite and members screens were tested in Week 1).
  const api = page.request;
  const h = { 'X-Requested-With': 'XMLHttpRequest' };
  expect((await api.post('/api/org/invites', { headers: h, data: { email: d.email, role: 'Member' } })).status()).toBe(204);
  const devCtx = await browser.newContext();
  const devPage = await devCtx.newPage();
  await devPage.goto(local(await lastLink(d.email), baseURL!));
  await devPage.getByLabel('Full name').fill(d.name);
  await devPage.getByLabel(/password/i).first().fill(password);
  await devPage.getByLabel('I agree').check();
  await devPage.getByRole('button', { name: /accept|join/i }).click();
  await expect(devPage).not.toHaveURL(/invite/);
  expect((await api.post(`/api/projects/${projectId}/members`, { headers: h, data: { email: d.email, role: 'Developer' } })).ok()).toBeTruthy();

  // Create a ticket from the board.
  await page.reload();
  await page.getByRole('banner').getByRole('button', { name: 'New ticket' }).click();
  const dialog = page.getByRole('dialog', { name: 'New ticket' });
  await expect(dialog.getByLabel('Status')).not.toHaveValue('');
  await dialog.getByLabel('Title').fill('Checkout button');
  await dialog.getByRole('button', { name: 'Create', exact: true }).click();
  await expect(page.getByText(`${key}-1`).first()).toBeVisible();

  // Move it on the board (Move to menu: same path as drag-drop, works for keyboard users).
  await page.getByRole('button', { name: `Move ${key}-1 to` }).click();
  await page.getByRole('menuitem', { name: 'In progress' }).click();
  const statuses: { id: string; name: string }[] = (await (await api.get(`/api/projects/${projectId}`)).json()).statuses;
  const inProgress = statuses.find((s) => s.name === 'In progress')!.id;
  await expect.poll(async () => (await (await api.get(`/api/tickets/${key}-1`)).json()).statusId).toBe(inProgress);

  // Comment with a mention.
  await page.goto(`/app/tickets/${key}-1`);
  const box = page.getByLabel('Write a comment');
  await box.fill('Can you look at this @Dan');
  await page.getByRole('listbox', { name: 'Mention someone' }).getByRole('option', { name: /Dana Dev/ }).click();
  await page.getByRole('button', { name: 'Comment', exact: true }).click();
  await expect(page.getByRole('region', { name: 'Comments' }).getByText('Dana Dev').first()).toBeVisible();

  // The developer sees the notification (worker → SignalR → bell) without reloading.
  await devPage.goto('/app/my-day');
  await expect(devPage.getByRole('link', { name: /Notifications, 1 unread/ })).toBeVisible({ timeout: 20_000 });
  await devPage.goto('/app/notifications');
  await expect(devPage.getByText(`${o.name} mentioned you`).first()).toBeVisible();
  await devCtx.close();
});
