import AxeBuilder from '@axe-core/playwright';
import { expect, test } from '@playwright/test';
import { lastLink } from './mail';

const run = Date.now().toString(36);
const h = { 'X-Requested-With': 'XMLHttpRequest' };
const PAGES = ['/app/my-day', '/app/board', '/app/dashboard', '/app/notifications', '/app/profile'];

/** axe (WCAG 2.2 A/AA) on the beta screens: desktop + 390 px, light + dark. */
test.describe('accessibility', () => {
  test.skip(({ browserName }) => browserName !== 'chromium', 'axe once is enough');

  test('sign in has no WCAG A/AA violations', async ({ page }) => {
    await page.goto('/app/sign-in');
    await expect(page.getByRole('button', { name: /sign in/i })).toBeVisible();
    expect(await violations(page)).toEqual([]);
  });

  test('signed-in beta screens have no WCAG A/AA violations', async ({ page, baseURL }) => {
    const email = `axe.${run}@e2e.test`;
    await page.request.post('/api/auth/signup', { headers: h, data: { name: 'Axe Owner', email, password: `axe-pass-${run}-ok`, orgName: `Axe ${run}`, acceptTerms: true } });
    const link = new URL(await lastLink(email));
    await page.goto(new URL(link.pathname + link.search, baseURL).toString());
    await expect(page).toHaveURL(/dashboard/);
    const project = await page.request.post('/api/projects', { headers: h, data: { template: 'Scrum', name: 'Axe app', key: 'AXE', sprintLengthWeeks: 2, estimates: 'Points', visibility: 'Org', people: [] } });
    const { id } = await project.json();
    await page.request.post(`/api/projects/${id}/tickets`, { headers: h, data: { type: 'Task', title: 'Axe ticket' } });

    const found: string[] = [];
    for (const theme of ['light', 'dark']) {
      for (const width of [1280, 390]) {
        await page.setViewportSize({ width, height: 900 });
        await page.evaluate((t) => localStorage.setItem('pm.theme', t), theme);
        for (const path of PAGES) {
          await page.goto(path);
          await page.waitForLoadState('networkidle');
          for (const v of await violations(page)) found.push(`${theme} ${width}px ${path}: ${v}`);
        }
      }
    }
    expect(found).toEqual([]);
  });
});

/** Milestone 2: screens added in Weeks 3–5, light + dark, desktop + 390 px. "Serious" and "critical" fail; others are listed. */
test.describe('accessibility, Milestone 2 screens', () => {
  test.skip(({ browserName }) => browserName !== 'chromium', 'axe once is enough');

  test('backlog, edit sprint, settings tabs, Drive, attachments, health card, team tabs and Timesheet', async ({ page }) => {
    test.setTimeout(300_000);
    const email = `axe2.${run}@e2e.test`;
    const api = page.request;
    await api.post('/api/auth/signup', { headers: h, data: { name: 'Axe Two', email, password: `axe-pass-${run}-ok`, orgName: `Axe2 ${run}`, acceptTerms: true } });
    const link = new URL(await lastLink(email));
    await api.post('/api/auth/verify-email', { headers: h, data: { userId: link.searchParams.get('userId'), token: link.searchParams.get('token') } });
    const { id } = await (await api.post('/api/projects', { headers: h, data: { template: 'Scrum', name: 'Axe two', key: 'AXT', sprintLengthWeeks: 2, estimates: 'PointsAndHours', visibility: 'Org', people: [] } })).json();
    const sprint = await (await api.post(`/api/projects/${id}/sprints`, { headers: h, data: {} })).json();
    const t = await (await api.post(`/api/projects/${id}/tickets`, { headers: h, data: { type: 'Task', title: 'Axe ticket', points: 3, hours: 4 } })).json();
    await api.patch(`/api/tickets/${t.id}`, { headers: h, data: { sprintId: sprint.id } });
    await api.post(`/api/projects/${id}/sprints/${sprint.id}/start`, { headers: h });
    await api.post(`/api/projects/${id}/fields`, { headers: h, data: { name: 'Env', type: 'SingleSelect', options: ['Staging', 'Prod'], required: false } });
    await api.post(`/api/tickets/${t.id}/time`, { headers: h, data: { minutes: 45, day: new Date().toISOString().slice(0, 10), note: 'axe' } });
    const up = await (await api.post(`/api/projects/${id}/drive/uploads`, { headers: h, data: { name: 'notes.pdf', size: 9, ticketId: t.id } })).json();
    await fetch(up.uploadUrl, { method: 'PUT', headers: { 'x-ms-blob-type': 'BlockBlob' }, body: '%PDF-1.4\n' });
    await api.post(`/api/projects/${id}/drive/files/${up.fileId}/confirm`, { headers: h });
    await api.post('/api/org/invites', { headers: h, data: { email: `rep.${run}@e2e.test`, role: 'Member' } });
    const token = new URL(await lastLink(`rep.${run}@e2e.test`)).searchParams.get('token')!;
    const rep = await (await page.context().browser()!.newContext({ baseURL: test.info().project.use.baseURL })).request;
    await rep.post(`/api/invites/${encodeURIComponent(token)}/accept`, { headers: h, data: { name: 'Rep Ort', password: `axe-pass-${run}-ok`, acceptTerms: true } });
    const me = await (await api.get('/api/auth/me')).json();
    const members: { userId: string; email: string }[] = await (await api.get('/api/org/members')).json();
    const repId = members.find((m) => m.email.startsWith('rep.'))!.userId;
    await api.patch(`/api/org/members/${repId}`, { headers: h, data: { reportsToUserId: me.userId } });

    type Screen = [string, string, ((p: import('@playwright/test').Page) => Promise<void>)?];
    const screens: Screen[] = [
      ['backlog', `/app/projects/${id}/backlog`],
      ['edit sprint', `/app/projects/${id}/backlog`, async (p) => p.getByRole('button', { name: 'Edit sprint' }).click()],
      ['sprints tab', `/app/projects/${id}/settings/sprints`],
      ['estimation tab', `/app/projects/${id}/settings/estimation`],
      ['fields tab', `/app/projects/${id}/settings/fields`],
      ['drive', `/app/projects/${id}/drive`],
      ['ticket attachments', '/app/tickets/AXT-1'],
      ['health card', '/app/dashboard', async (p) => p.getByRole('tab', { name: 'Project' }).click()],
      ['my team', '/app/dashboard', async (p) => p.getByRole('tab', { name: 'My team' }).click()],
      ['my reports', '/app/dashboard', async (p) => p.getByRole('tab', { name: 'My reports' }).click()],
      ['timesheet', '/app/timesheet'],
    ];
    const serious: string[] = [];
    const other: string[] = [];
    for (const theme of ['light', 'dark']) {
      for (const width of [1280, 390]) {
        await page.setViewportSize({ width, height: 900 });
        await page.goto('/app/my-day');
        await page.evaluate((th) => localStorage.setItem('pm.theme', th), theme);
        for (const [name, path, open] of screens) {
          await page.goto(path);
          await page.waitForLoadState('networkidle');
          if (open) {
            await open(page);
            await page.waitForLoadState('networkidle');
          }
          for (const v of await violations(page)) (/\((serious|critical)\)/.test(v) ? serious : other).push(`${theme} ${width}px ${name}: ${v}`);
        }
      }
    }
    if (other.length) console.log(`Minor/moderate axe findings:\n${other.join('\n')}`);
    expect(serious).toEqual([]);
  });
});

async function violations(page: import('@playwright/test').Page): Promise<string[]> {
  // Measure the settled page, not a card halfway through its fade-in.
  await page.evaluate(() => Promise.race([Promise.all(document.getAnimations().map((a) => a.finished.catch(() => null))), new Promise((r) => setTimeout(r, 2000))]));
  const r = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']).analyze();
  return r.violations.map((v) => `${v.id} (${v.impact}) ×${v.nodes.length}: ${v.nodes.slice(0, 3).map((n) => n.target.join(' ')).join(' | ')}`);
}
