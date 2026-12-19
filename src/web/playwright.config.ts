import { defineConfig, devices } from '@playwright/test';

/**
 * Milestone E2E (Chromium + WebKit + Firefox). Servers are not started here: run the API (with Email__DropFolder set),
 * the worker and `ng serve`, then point E2E_BASE_URL / E2E_MAIL_DIR at them.
 */
export default defineConfig({
  testDir: './e2e',
  timeout: 90_000,
  fullyParallel: false,
  workers: 1,
  reporter: 'list',
  use: { baseURL: process.env['E2E_BASE_URL'] ?? 'http://localhost:4200', trace: 'retain-on-failure' },
  projects: [
    { name: 'chromium', use: { ...devices['Desktop Chrome'] } },
    { name: 'webkit', use: { ...devices['Desktop Safari'] } },
    { name: 'firefox', use: { ...devices['Desktop Firefox'] } },
  ],
});
