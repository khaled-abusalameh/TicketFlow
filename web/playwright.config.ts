import { defineConfig } from '@playwright/test';
export default defineConfig({
  testDir: './e2e',
  testIgnore: [
    ...(process.env['TICKETFLOW_LIVE'] ? [] : ['**/live.spec.ts']),
    ...(process.env['TICKETFLOW_FULL_STACK'] ? [] : ['**/worker.spec.ts']),
  ],
  fullyParallel: false,
  workers: 1,
  timeout: 45000,
  expect: { timeout: 10000 },
  reporter: [['list'], ['html', { open: 'never' }]],
  use: { baseURL: 'http://127.0.0.1:4207', trace: 'retain-on-failure', reducedMotion: 'reduce' },
  webServer: {
    command: 'npm start -- --host 127.0.0.1 --port 4207',
    url: 'http://127.0.0.1:4207',
    reuseExistingServer: !process.env['CI'],
    timeout: 120000,
  },
});
