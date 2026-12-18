import AxeBuilder from '@axe-core/playwright';
import { expect, test } from '@playwright/test';
import { lastLink } from './mail';

const run = Date.now().toString(36);
const h = { 'X-Requested-With': 'XMLHttpRequest' };
const PAGES = ['/my-day', '/board', '/dashboard', '/notifications', '/profile'];

/** axe (WCAG 2.2 A/AA) on the beta screens: desktop + 390 px, light + dark. */
test.describe('accessibility', () => {
  test.skip(({ browserName }) => browserName !== 'chromium', 'axe once is enough');

  test('sign in has no WCAG A/AA violations', async ({ page }) => {
    await page.goto('/sign-in');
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

async function violations(page: import('@playwright/test').Page): Promise<string[]> {
  // Measure the settled page, not a card halfway through its fade-in.
  await page.evaluate(() => Promise.race([Promise.all(document.getAnimations().map((a) => a.finished.catch(() => null))), new Promise((r) => setTimeout(r, 2000))]));
  const r = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']).analyze();
  return r.violations.map((v) => `${v.id} (${v.impact}) ×${v.nodes.length}: ${v.nodes.slice(0, 3).map((n) => n.target.join(' ')).join(' | ')}`);
}
