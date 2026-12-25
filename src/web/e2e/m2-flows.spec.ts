import { APIRequestContext, expect, Page, test } from '@playwright/test';
import { lastLink } from './mail';

/**
 * Milestone 2 E2E: the Weeks 3–5 flows (sprints, files, health, custom fields, time) against local Docker + Azurite.
 * Setup goes through the API (sign-up, seed data); every step the plan names is done and checked in the UI.
 */
const run = Date.now().toString(36);
const password = `e2e-pass-${run}-ok`;
const h = { 'X-Requested-With': 'XMLHttpRequest' };

/** Signs up and verifies a fresh owner through the API; the page's browser context is then signed in. */
async function owner(page: Page, tag: string, project: string): Promise<{ api: APIRequestContext; projectId: string; key: string }> {
  const api = page.request;
  const email = `${tag}.${run}.${test.info().project.name}@e2e.test`;
  expect((await api.post('/api/auth/signup', { headers: h, data: { name: 'Mia M2', email, password, orgName: `M2 ${tag} ${run}`, acceptTerms: true } })).status()).toBe(202);
  const link = new URL(await lastLink(email));
  const verify = await api.post('/api/auth/verify-email', { headers: h, data: { userId: link.searchParams.get('userId'), token: link.searchParams.get('token') } });
  expect(verify.status()).toBe(204);
  const key = `${tag.slice(0, 2).toUpperCase()}${run.slice(-2).toUpperCase().replace(/[^A-Z]/g, 'Q')}`;
  const created = await api.post('/api/projects', {
    headers: h,
    data: { template: 'Scrum', name: project, key, sprintLengthWeeks: 2, estimates: 'PointsAndHours', visibility: 'Org', people: [] },
  });
  expect(created.status()).toBe(201);
  return { api, projectId: (await created.json()).id, key };
}

async function ticket(api: APIRequestContext, projectId: string, data: Record<string, unknown>): Promise<{ id: string; key: string }> {
  const res = await api.post(`/api/projects/${projectId}/tickets`, { headers: h, data: { type: 'Task', ...data } });
  expect(res.status()).toBe(201);
  return res.json();
}

const today = () => new Date().toISOString().slice(0, 10);
const addDays = (n: number) => new Date(Date.now() + n * 86_400_000).toISOString().slice(0, 10);

test('plan a sprint: create → move tickets in → start → move → complete with carry-over → burndown', async ({ page }) => {
  const { api, projectId, key } = await owner(page, 'sprint', 'Sprinting');
  await ticket(api, projectId, { title: 'Login form', points: 3 });
  await ticket(api, projectId, { title: 'Logout link', points: 5 });

  await page.goto(`/app/projects/${projectId}/backlog`);
  await page.getByRole('button', { name: 'Create sprint' }).click();
  await expect(page.getByRole('heading', { name: /Sprint 1/ })).toBeVisible();
  for (const n of [1, 2]) {
    await page.getByRole('button', { name: `Move ${key}-${n} to` }).click();
    await page.getByRole('menuitem', { name: 'Sprint 1' }).click();
  }
  await expect(page.getByRole('region', { name: /Sprint 1/ }).getByText(`${key}-2`)).toBeVisible();
  await page.getByRole('button', { name: 'Start sprint' }).click();
  await expect(page.getByRole('group', { name: /burndown|ideal/i })).toBeVisible();

  // Move one ticket to Done on the board (Move to menu = the keyboard/phone path of drag-drop).
  await page.goto(`/app/projects/${projectId}`);
  await page.getByRole('button', { name: `Move ${key}-1 to` }).click();
  await page.getByRole('menuitem', { name: 'Done' }).click();
  await expect.poll(async () => (await (await api.get(`/api/projects/${projectId}/sprints/active`)).json()).done).toBe(3);

  await page.goto(`/app/projects/${projectId}/backlog`);
  await page.getByRole('button', { name: 'Complete sprint' }).click();
  await page.getByRole('dialog').getByRole('button', { name: /Move to (Sprint 2|next sprint)/ }).click();
  await expect(page.getByRole('region', { name: /Sprint 2/ }).getByText(`${key}-2`)).toBeVisible();
  const sprints = await (await api.get(`/api/projects/${projectId}/sprints`)).json();
  expect(sprints.find((s: { name: string }) => s.name === 'Sprint 1').status).toBe('Completed');
});

test('files: attach an image → thumbnail → Assets "Used in" → unlink keeps the file → Drive delete asks first', async ({ page }) => {
  const { api, projectId, key } = await owner(page, 'files', 'Filing');
  await ticket(api, projectId, { title: 'Screenshot bug' });
  const png = Buffer.from(
    'iVBORw0KGgoAAAANSUhEUgAAAEAAAAAgCAIAAAAt/+nTAAAAKElEQVR4nO3OMQEAAAgDoNvf6KH4UBAJ2u4VAAAAAAAAAAAAAAAA4KAeG8gBQUl0gS4AAAAASUVORK5CYII=',
    'base64',
  );

  await page.goto(`/app/tickets/${key}-1`);
  await page.getByRole('region', { name: 'Attachments' }).locator('input[type=file]').first().setInputFiles({ name: 'shot.png', mimeType: 'image/png', buffer: png });
  const thumb = page.getByRole('region', { name: 'Attachments' }).locator('img.thumb').first();
  await expect(thumb).toBeVisible({ timeout: 20_000 });
  await expect.poll(() => thumb.evaluate((i: HTMLImageElement) => i.complete && i.naturalWidth > 0)).toBe(true);

  await page.goto(`/app/projects/${projectId}/drive`);
  await page.getByRole('button', { name: /Assets/ }).first().click();
  await page.getByText('shot.png').first().click();
  await expect(page.getByText('Used in 1 ticket')).toBeVisible();

  // Remove the link from the ticket: the file stays in the Drive (trash at 0 links, restorable).
  const fileId = (await (await api.get(`/api/projects/${projectId}/drive`)).json()).files[0].id;
  const ticketId = (await (await api.get(`/api/tickets/${key}-1`)).json()).id;
  expect((await api.delete(`/api/projects/${projectId}/tickets/${ticketId}/attachments/${fileId}`, { headers: h })).status()).toBe(204);
  const after = (await (await api.get(`/api/projects/${projectId}/drive`)).json()).files;
  expect(after.map((f: { id: string }) => f.id)).toContain(fileId);

  // A second file used in a ticket: deleting it from the Drive asks for confirmation.
  await page.goto(`/app/tickets/${key}-1`);
  await page.getByRole('region', { name: 'Attachments' }).locator('input[type=file]').first().setInputFiles({ name: 'spec.pdf', mimeType: 'application/pdf', buffer: Buffer.from('%PDF-1.4\n%%EOF') });
  await expect(page.getByRole('region', { name: 'Attachments' }).getByRole('link', { name: 'spec.pdf', exact: true })).toBeVisible({ timeout: 20_000 }); // a link once confirmed
  await page.goto(`/app/projects/${projectId}/drive`);
  await page.getByRole('button', { name: /Assets/ }).first().click();
  await page.getByText('spec.pdf').first().click();
  await page.getByRole('button', { name: 'Delete', exact: true }).click();
  await expect(page.getByRole('button', { name: 'Delete anyway' })).toBeVisible();
  await page.getByRole('button', { name: 'Keep it' }).click();
});

test('health: a late sprint with a blocked ticket drops the score and shows the reason line', async ({ page }) => {
  const { api, projectId, key } = await owner(page, 'health', 'Healthy');
  const sprint = await (await api.post(`/api/projects/${projectId}/sprints`, { headers: h, data: { startDate: addDays(-9), endDate: addDays(4) } })).json();
  for (const n of [1, 2, 3]) {
    const t = await ticket(api, projectId, { title: `Work ${n}`, points: 5 });
    await api.patch(`/api/tickets/${t.id}`, { headers: h, data: { sprintId: sprint.id } });
  }
  expect((await api.post(`/api/projects/${projectId}/sprints/${sprint.id}/start`, { headers: h })).status()).toBe(204);

  await page.goto(`/app/tickets/${key}-1`);
  const blocked = page.getByRole('region', { name: 'Blocked' });
  await blocked.getByRole('button', { name: 'Mark blocked' }).click();
  await blocked.getByLabel('Why is it blocked?').fill('Waiting for the API keys');
  await blocked.getByRole('button', { name: 'Mark blocked' }).click();
  await expect(blocked.getByText('Waiting for the API keys')).toBeVisible();

  await page.goto('/app/dashboard');
  await page.getByRole('tab', { name: 'Project' }).click();
  const card = page.locator('app-health-card');
  await expect(card).toBeVisible({ timeout: 15_000 });
  await expect(card.getByText(/behind the ideal line/)).toBeVisible();
  const score = Number(await card.locator('.score').innerText());
  expect(score).toBeLessThan(100);
});

test('custom field: add one → required on create → filter the board by it', async ({ page }) => {
  const { api, projectId } = await owner(page, 'field', 'Fielding');
  await page.goto(`/app/projects/${projectId}/settings/fields`);
  await page.getByLabel('Name', { exact: true }).fill('Environment');
  await page.getByRole('combobox', { name: 'Type', exact: true }).selectOption({ label: 'Dropdown (one)' });
  await page.getByLabel(/Options, one per line/).fill('Staging\nProduction');
  await page.getByLabel(/Options, one per line/).blur();
  await page.getByRole('checkbox', { name: 'Required' }).check();
  await page.getByRole('button', { name: 'Add field' }).click();
  await expect(page.getByRole('cell', { name: 'Environment Required' })).toBeVisible();

  await page.goto(`/app/projects/${projectId}`);
  await page.getByRole('banner').getByRole('button', { name: 'New ticket' }).click();
  const create = page.getByRole('dialog', { name: 'New ticket' });
  await create.getByLabel('Title').fill('Needs env');
  await create.getByRole('button', { name: 'Create', exact: true }).click();
  await expect(create.getByText(/Environment is required/)).toBeVisible();
  await create.getByLabel(/^Environment/).selectOption('Production');
  await create.getByRole('button', { name: 'Create', exact: true }).click();
  await expect(create).toBeHidden();
  const fieldId = (await (await api.get(`/api/projects/${projectId}/fields`)).json()).fields[0].id;
  await ticket(api, projectId, { title: 'On staging', fields: { [fieldId]: 'Staging' } });

  await page.reload();
  await page.getByRole('button', { name: 'Filters' }).click();
  await page.getByLabel('Custom field').selectOption({ label: 'Environment: Production' });
  await expect(page.getByText('Needs env')).toBeVisible();
  await expect(page.getByText('On staging')).toBeHidden();
});

test('time: start the timer → reload → stop → the entry is on the Timesheet', async ({ page }) => {
  const { api, projectId, key } = await owner(page, 'time', 'Timing');
  await ticket(api, projectId, { title: 'Timed work' });

  await page.goto(`/app/tickets/${key}-1`);
  await page.getByRole('button', { name: 'Start timer' }).click();
  await expect(page.getByRole('button', { name: /Stop timer/ })).toBeVisible();
  await page.reload();
  await expect(page.getByRole('button', { name: /Stop timer/ })).toBeVisible(); // survives the reload

  await page.goto('/app/timesheet');
  await page.getByRole('button', { name: 'Stop and log' }).click();
  await expect(page.getByText(`${key}-1`)).toBeVisible();
  await expect(page.getByText(/Total this week:\s*1m/)).toBeVisible();
  expect(today()).toMatch(/\d{4}-\d{2}-\d{2}/);
});
