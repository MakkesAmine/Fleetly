import { defineConfig, devices } from '@playwright/test';

// Uses the Chromium of Playwright (npx playwright install chromium).
// To use an installed browser instead: PLAYWRIGHT_CHANNEL=msedge (or chrome).
const channel = process.env['PLAYWRIGHT_CHANNEL'];

// Tests the development server, or an application already running elsewhere:
// PLAYWRIGHT_BASE_URL=http://localhost:8090 for the one started by Docker Compose.
const runningApp = process.env['PLAYWRIGHT_BASE_URL'];
const baseURL = runningApp ?? 'http://localhost:4200';

export default defineConfig({
  testDir: 'e2e',
  fullyParallel: true,
  workers: 2,
  forbidOnly: !!process.env['CI'],
  retries: 0,
  reporter: 'list',
  use: { baseURL, channel, trace: 'retain-on-failure', actionTimeout: 6_000 },
  projects: [
    { name: 'desktop', use: { ...devices['Desktop Chrome'], channel } },
    {
      name: 'mobile',
      use: { ...devices['Pixel 7'], channel, viewport: { width: 375, height: 812 } },
    },
  ],
  webServer: runningApp
    ? undefined
    : { command: 'npm start', url: baseURL, reuseExistingServer: !process.env['CI'] },
});
