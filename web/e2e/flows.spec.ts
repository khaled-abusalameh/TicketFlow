import { test, expect } from '@playwright/test';
import { mountApi, FixtureState, EVENT_ID, ORDER_ID } from './fixtures';
test('two browser contexts compete for one seat, and only the winner can pay', async ({
  browser,
}) => {
  const a = await browser.newContext(),
    b = await browser.newContext();
  const state = new FixtureState();
  await mountApi(a, { role: 'Customer' }, state);
  await mountApi(b, { role: 'Customer', userId: 'bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb' }, state);
  const pages = await Promise.all([a.newPage(), b.newPage()]);
  for (const page of pages) {
    await page.goto('/events/' + EVENT_ID);
    await page.getByRole('gridcell', { name: /^A01,/ }).click();
  }
  await Promise.all(
    pages.map((page) => page.getByRole('button', { name: 'Hold this seat' }).click()),
  );
  await expect.poll(() => pages.filter((p) => p.url().includes('/checkout/')).length).toBe(1);
  const winner = pages.find((p) => p.url().includes('/checkout/'))!,
    loser = pages.find((p) => !p.url().includes('/checkout/'))!;
  await expect(loser.getByRole('alert')).toContainText('Another customer');
  await winner.getByRole('button', { name: 'Confirm demo payment' }).click();
  await expect(winner.getByRole('heading', { name: 'YOU’RE ON THE LIST.' })).toBeVisible();
  expect(state.holds).toBe(1);
  expect(state.paid).toBe(1);
  await winner.getByRole('link', { name: 'Go to my tickets' }).click();
  await expect(winner.locator('app-qr img')).toHaveCount(2);
  await a.close();
  await b.close();
});
test('a payment retry keeps its idempotency key', async ({ page, context }) => {
  const state = await mountApi(context, { paymentFailure: true });
  await page.goto('/checkout/' + ORDER_ID);
  await page.getByRole('button', { name: 'Confirm demo payment' }).click();
  await expect(page.getByRole('alert')).toContainText('temporarily unavailable');
  await page.getByRole('button', { name: 'Confirm demo payment' }).click();
  await expect(page.getByRole('heading', { name: 'YOU’RE ON THE LIST.' })).toBeVisible();
  const requests = state.calls.filter((c) => c.path.endsWith('/payment'));
  expect(requests).toHaveLength(2);
  expect(requests[0].key).toBe(requests[1].key);
  expect(state.paid).toBe(1);
});
test('an expired hold cannot submit payment', async ({ page, context }) => {
  const state = await mountApi(context, { expired: true });
  await page.goto('/checkout/' + ORDER_ID);
  await expect(page.getByRole('timer')).toHaveText('00:00');
  await expect(page.getByRole('button', { name: 'Confirm demo payment' })).toHaveCount(0);
  await expect(page.getByRole('link', { name: 'Choose a seat', exact: true })).toBeVisible();
  expect(state.paid).toBe(0);
});
test('keyboard seat geometry does not mirror in Arabic', async ({ page, context }) => {
  await mountApi(context);
  await page.addInitScript(() => localStorage.setItem('tf-language', 'ar'));
  await page.goto('/events/' + EVENT_ID);
  const first = page.getByRole('gridcell', { name: /^A01,/ });
  await first.focus();
  await page.keyboard.press('ArrowRight');
  await expect(page.getByRole('gridcell', { name: /^A02,/ })).toBeFocused();
  await page.keyboard.press('ArrowDown');
  await expect(page.getByRole('gridcell', { name: /^B02,/ })).toBeFocused();
  await page.keyboard.press('Home');
  await page.keyboard.press('Enter');
  await expect(page.getByRole('gridcell', { name: /^B01,/ })).toHaveAttribute(
    'aria-selected',
    'true',
  );
});
test('search is debounced and an empty programme has a reset', async ({ page, context }) => {
  const state = await mountApi(context);
  await page.goto('/');
  await expect(page.locator('.event-row')).toHaveCount(3);
  await page.getByRole('searchbox').fill('missing show');
  await expect(page.getByRole('heading', { name: 'Let’s find another night.' })).toBeVisible();
  await page.getByRole('button', { name: 'Clear search' }).click();
  await expect(page.locator('.event-row')).toHaveCount(3);
  expect(state.calls.filter((c) => c.path === '/events').length).toBeLessThanOrEqual(4);
});
test('authentication validates input and returns to the selected seat', async ({
  page,
  context,
}) => {
  await mountApi(context, { signedIn: false });
  await page.goto(
    '/login?returnUrl=' +
      encodeURIComponent('/events/' + EVENT_ID + '?seat=00000000-0000-4000-8000-000000000001'),
  );
  await page.getByRole('button', { name: 'Sign in', exact: true }).click();
  await expect(page.locator('#auth-errors')).toBeFocused();
  await page.getByLabel('Email address').fill('lina@example.test');
  await page.getByLabel('Password', { exact: true }).fill('long-test-passphrase');
  await page.getByRole('button', { name: 'Sign in', exact: true }).click();
  await expect(page).toHaveURL(/\/events\//);
  await expect(page.getByRole('gridcell', { name: /^A01,/ })).toHaveAttribute(
    'aria-selected',
    'true',
  );
});
test('organizer creates a draft and polls a queued export before downloading', async ({
  page,
  context,
}) => {
  const state = await mountApi(context);
  await page.goto('/organizer');
  await expect(page.locator('.kpis')).toBeVisible();
  await page.getByText('Create a new event', { exact: true }).click();
  await page.getByLabel('Event name', { exact: true }).fill('Winter Courtyard');
  await page.getByLabel('Venue', { exact: true }).fill('The Courtyard');
  await page.getByRole('button', { name: 'Save draft' }).click();
  await expect(page.getByText('Winter Courtyard', { exact: true })).toBeVisible();
  expect(state.drafts).toHaveLength(1);
  await page.getByRole('button', { name: 'Export revenue' }).click();
  await expect(page.getByRole('button', { name: 'Download CSV' })).toBeVisible();
  const downloading = page.waitForEvent('download');
  await page.getByRole('button', { name: 'Download CSV' }).click();
  expect((await downloading).suggestedFilename()).toBe('ticketflow-revenue.csv');
});
test('empty tickets and a failed programme offer useful recovery', async ({ page, context }) => {
  const options = { emptyTickets: true, failEvents: true };
  await mountApi(context, options);
  await page.goto('/tickets');
  await expect(page.getByRole('heading', { name: 'Your first stub is waiting.' })).toBeVisible();
  await page.getByRole('link', { name: 'Find your next night' }).click();
  await expect(page.getByRole('alert')).toBeVisible();
  options.failEvents = false;
  await page.getByRole('button', { name: 'Try again' }).click();
  await expect(page.locator('.event-row')).toHaveCount(3);
});
