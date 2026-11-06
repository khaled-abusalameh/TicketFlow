import { test, expect } from '@playwright/test';
import AxeBuilder from '@axe-core/playwright';
import { mountApi, events, ORDER_ID } from './fixtures';
import { BookingManagement } from '../src/app/generated/models';
const booking = (): BookingManagement => ({
  orderId: ORDER_ID,
  event: events[0],
  seats: ['A01', 'A02'].map((label, i) => ({
    seatId: `seat-${i}`,
    label,
    tier: 'Stalls',
    amount: 35,
    currency: 'JOD',
  })),
  status: 'Paid',
  amount: 70,
  currency: 'JOD',
  canCancel: true,
  blockedReason: null,
  cancellation: null,
});
for (const language of ['en', 'ar']) {
  test(`whole-group cancellation confirmation and refund receipt in ${language}`, async ({
    page,
    context,
  }, info) => {
    await mountApi(context);
    let current = booking();
    let calls = 0;
    await context.route('**/api/v1/bookings**', async (route) => {
      if (route.request().method() === 'POST') {
        calls++;
        expect(route.request().headers()['idempotency-key']).toMatch(/^[0-9a-f-]{36}$/);
        current = {
          ...current,
          status: 'Cancelled',
          canCancel: false,
          blockedReason: 'closed',
          cancellation: {
            status: 'Refunded',
            refundAmount: 70,
            currency: 'JOD',
            reason: route.request().postDataJSON().reason,
            requestedAt: new Date().toISOString(),
            completedAt: new Date().toISOString(),
            refundReference: 'sim-refund-fixture',
          },
        };
      }
      return route.fulfill({
        json: new URL(route.request().url()).pathname.endsWith('/bookings') ? [current] : current,
      });
    });
    await page.addInitScript((lang) => localStorage.setItem('tf-language', lang), language);
    await page.setViewportSize({ width: language === 'ar' ? 390 : 1440, height: 1000 });
    await page.goto('/bookings/' + ORDER_ID);
    await page
      .locator('#cancel-reason')
      .fill(language === 'ar' ? 'تغيّرت خطط المجموعة' : 'Our group plans changed');
    await page
      .getByRole('button', { name: language === 'ar' ? 'مراجعة الإلغاء' : 'Review cancellation' })
      .click();
    expect(calls).toBe(0);
    const dialog = page.getByRole('dialog');
    await expect(dialog).toContainText('A01');
    await expect(dialog).toContainText('A02');
    expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);
    await dialog
      .getByRole('button', { name: language === 'ar' ? 'رجوع' : 'Back', exact: true })
      .click();
    expect(calls).toBe(0);
    await page
      .getByRole('button', { name: language === 'ar' ? 'مراجعة الإلغاء' : 'Review cancellation' })
      .click();
    await dialog
      .getByRole('button', {
        name: language === 'ar' ? 'تأكيد الإلغاء' : 'Confirm cancellation',
        exact: true,
      })
      .click();
    await expect(dialog).not.toBeVisible();
    await expect(page.locator('.booking-detail')).toContainText('sim-refund-fixture');
    expect(calls).toBe(1);
    await expect(page.locator('#cancel-reason')).toHaveCount(0);
    expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);
    expect(
      await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth),
    ).toBeTruthy();
    await page.screenshot({
      path: info.outputPath('refunded-' + language + '.png'),
      fullPage: true,
    });
  });
}
test('uncertain cancellation retries one key and shows pending recovery without claiming a refund', async ({
  page,
  context,
}) => {
  await mountApi(context);
  const keys: string[] = [];
  const item = booking();
  await context.route('**/api/v1/bookings**', async (route) => {
    if (route.request().method() !== 'POST')
      return route.fulfill({
        json: new URL(route.request().url()).pathname.endsWith('/bookings') ? [item] : item,
      });
    keys.push(route.request().headers()['idempotency-key']);
    if (keys.length === 1)
      return route.fulfill({
        status: 503,
        json: { title: 'Unavailable', detail: 'Retry this request.' },
      });
    return route.fulfill({
      json: {
        ...item,
        status: 'RefundPending',
        canCancel: false,
        blockedReason: 'closed',
        cancellation: {
          status: 'RefundPending',
          refundAmount: 70,
          currency: 'JOD',
          reason: 'Plans changed',
          requestedAt: new Date().toISOString(),
          completedAt: null,
          refundReference: null,
        },
      },
    });
  });
  await page.goto('/bookings/' + ORDER_ID);
  await page.locator('#cancel-reason').fill('Plans changed');
  await page.getByRole('button', { name: 'Review cancellation' }).click();
  await page.getByRole('button', { name: 'Confirm cancellation', exact: true }).click();
  await expect(page.getByRole('dialog').getByRole('alert')).toBeVisible();
  await page.getByRole('button', { name: 'Confirm cancellation', exact: true }).click();
  await expect(page.locator('.booking-detail')).toContainText('Automatic retries are active');
  expect(keys).toHaveLength(2);
  expect(keys[0]).toBe(keys[1]);
  await expect(page.locator('#cancel-reason')).toHaveCount(0);
});
test('admitted booking exposes no cancellation action', async ({ page, context }) => {
  await mountApi(context);
  const item = { ...booking(), canCancel: false, blockedReason: 'admitted' };
  await context.route('**/api/v1/bookings**', (route) =>
    route.fulfill({
      json: new URL(route.request().url()).pathname.endsWith('/bookings') ? [item] : item,
    }),
  );
  await page.goto('/bookings/' + ORDER_ID);
  await expect(page.locator('.booking-detail')).toContainText(
    'The whole booking cannot be cancelled',
  );
  await expect(page.getByRole('button', { name: 'Review cancellation' })).toHaveCount(0);
});
