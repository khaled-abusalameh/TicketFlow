import { test, expect } from '@playwright/test';
import { randomUUID } from 'node:crypto';

// No API fixtures: real Kestrel, SQL Server and Redis are owned by BrowserTests.cs.
test('two browser accounts race through real HTTP and SQL', async ({ browser, baseURL }) => {
  test.setTimeout(150000);
  const event = process.env['TICKETFLOW_LIVE_EVENT'];
  expect(event).toBeTruthy();
  const contexts = await Promise.all([
    browser.newContext({ baseURL }),
    browser.newContext({ baseURL }),
  ]);
  const pages = await Promise.all(contexts.map((c) => c.newPage()));
  try {
    for (const [index, page] of pages.entries()) {
      await page.goto('/register?returnUrl=' + encodeURIComponent('/events/' + event));
      await page.getByLabel('Your name').fill('Browser Guest ' + index);
      await page.getByLabel('Email address').fill('browser-' + randomUUID() + '@example.test');
      await page
        .getByLabel('Password', { exact: true })
        .fill('A long browser test passphrase 2026!');
      await page.getByRole('button', { name: 'Create account', exact: true }).click();
      await expect(page).toHaveURL(new RegExp('/events/' + event + '$'));
      await expect(page.getByRole('gridcell')).toHaveCount(500);
      await page.getByRole('gridcell', { name: /^A01,/ }).click();
    }
    // Release both genuine HTTP requests together; responses are never mocked.
    let arrivals = 0;
    let release!: () => void;
    const both = new Promise<void>((resolve) => {
      release = resolve;
    });
    for (const page of pages)
      await page.route('**/api/v1/events/*/holds', async (route) => {
        arrivals++;
        if (arrivals === 2) release();
        await both;
        await route.continue();
      });
    await Promise.all(
      pages.map((page) =>
        page.getByRole('button', { name: 'Hold this seat', exact: true }).click(),
      ),
    );
    await expect
      .poll(() => pages.filter((page) => page.url().includes('/checkout/')).length)
      .toBe(1);
    const winner = pages.find((page) => page.url().includes('/checkout/'))!;
    const loser = pages.find((page) => !page.url().includes('/checkout/'))!;
    await expect(loser.getByRole('alert')).toBeVisible();
    await winner.getByRole('button', { name: 'Confirm demo payment', exact: true }).click();
    await expect(winner.getByRole('heading', { name: 'YOU’RE ON THE LIST.' })).toBeVisible();
    await winner.goto('/tickets');
    await expect(winner.locator('.ticket-item')).toHaveCount(1);
    await expect(winner.locator('.seat-number')).toHaveText('A01');
    // This harness intentionally has no worker; do not assert a ready projection or QR.
    await expect(winner.locator('.ticket .badge')).toHaveText('Preparing');
    await loser.goto('/tickets');
    await expect(loser.getByRole('heading', { name: 'Your first stub is waiting.' })).toBeVisible();
  } finally {
    await Promise.all(contexts.map((context) => context.close()));
  }
});
