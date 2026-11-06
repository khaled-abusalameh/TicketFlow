import { test, expect } from '@playwright/test';
import AxeBuilder from '@axe-core/playwright';
import { mountApi, events, ORDER_ID } from './fixtures';
import { EventCancellationView } from '../src/app/generated/models';
const view = (): EventCancellationView => ({
  event: events[0],
  status: 'Preview',
  canCancel: true,
  blockedReason: null,
  reason: null,
  requestedAt: null,
  totalBookings: 1,
  completedBookings: 0,
  pendingBookings: 1,
  retryingBookings: 0,
  totals: [{ currency: 'JOD', paidAmount: 70, refundedAmount: 35, remainingAmount: 35 }],
  bookings: [
    {
      orderId: ORDER_ID,
      status: 'Preview',
      paidAmount: 70,
      refundedAmount: 35,
      currency: 'JOD',
      attempts: 0,
      lastError: null,
    },
  ],
  offset: 0,
});
for (const language of ['en', 'ar']) {
  test(`event cancellation review and progress ${language}`, async ({ page, context }, info) => {
    await mountApi(context);
    let current = view();
    let calls = 0;
    let key = '';
    await context.route('**/api/v1/event-cancellations**', async (route) => {
      if (route.request().method() === 'POST') {
        calls++;
        const nextKey = route.request().headers()['idempotency-key'];
        expect(nextKey).toMatch(/^[0-9a-f-]{36}$/);
        if (calls === 1) {
          key = nextKey;
          return route.fulfill({ status: 503, json: { title: 'Temporary interruption' } });
        }
        expect(nextKey).toBe(key);
        current = {
          ...current,
          canCancel: false,
          status: 'Processing',
          reason: route.request().postDataJSON().reason,
          requestedAt: new Date().toISOString(),
          bookings: current.bookings.map((b) => ({ ...b, status: 'RefundPending' })),
        };
      }
      return route.fulfill({
        status: route.request().method() === 'POST' ? 202 : 200,
        json: new URL(route.request().url()).pathname.endsWith('/event-cancellations')
          ? [{ ...events[0], status: 'Published' }]
          : current,
      });
    });
    await page.addInitScript((lang) => localStorage.setItem('tf-language', lang), language);
    await page.setViewportSize({ width: language === 'ar' ? 390 : 1440, height: 1000 });
    await page.goto(`/event-cancellations?event=${events[0].id}`);
    await expect(page.getByRole('heading', { name: events[0].title })).toBeVisible();
    await page
      .getByRole('button', {
        name: language === 'ar' ? 'مراجعة الإلغاء' : 'Review cancellation',
        exact: true,
      })
      .click();
    const dialog = page.getByRole('dialog');
    await expect(dialog).toBeVisible();
    const confirm = dialog.getByRole('button', {
      name: language === 'ar' ? 'تأكيد إلغاء الفعالية' : 'Confirm event cancellation',
      exact: true,
    });
    await expect(confirm).toBeDisabled();
    await page.locator('#event-reason').fill('The venue cannot host this event');
    await confirm.click();
    await expect(dialog.getByRole('alert')).toBeVisible();
    await confirm.click();
    await expect(dialog).not.toBeVisible();
    await expect(
      page.getByRole('heading', {
        name: language === 'ar' ? 'الاسترجاعات قيد المعالجة' : 'Refunds in progress',
      }),
    ).toBeVisible();
    expect(calls).toBe(2);
    await page.screenshot({
      path: info.outputPath(`event-cancellation-${language}-processing.png`),
      fullPage: true,
    });
    expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(
      true,
    );
    current = {
      ...current,
      status: 'Completed',
      completedBookings: 1,
      pendingBookings: 0,
      totals: [{ currency: 'JOD', paidAmount: 70, refundedAmount: 70, remainingAmount: 0 }],
      bookings: current.bookings.map((b) => ({ ...b, status: 'Completed', refundedAmount: 70 })),
    };
    await page
      .getByRole('button', { name: language === 'ar' ? 'تحديث الحالة' : 'Refresh status' })
      .click();
    await expect(
      page.getByRole('heading', { name: language === 'ar' ? 'مكتمل' : 'Completed', exact: true }),
    ).toBeVisible();
    await page.screenshot({
      path: info.outputPath(`event-cancellation-${language}-completed.png`),
      fullPage: true,
    });
  });
}
test('event monitor respects inaccessible and admitted events', async ({ page, context }) => {
  await mountApi(context);
  let denied = true;
  await context.route('**/api/v1/event-cancellations**', (route) =>
    route.fulfill(
      denied
        ? { status: 404, json: { title: 'Event unavailable' } }
        : {
            json: new URL(route.request().url()).pathname.endsWith('/event-cancellations')
              ? [{ ...events[0], status: 'Published' }]
              : { ...view(), canCancel: false, blockedReason: 'admitted' },
          },
    ),
  );
  await page.goto(`/event-cancellations?event=${events[0].id}`);
  await expect(page.getByRole('alert')).toBeVisible();
  await expect(page.getByRole('button', { name: 'Review cancellation', exact: true })).toHaveCount(
    0,
  );
  denied = false;
  await page.reload();
  await expect(
    page.getByText('A ticket has already entered. This event cannot be cancelled.'),
  ).toBeVisible();
  await expect(page.getByRole('button', { name: 'Review cancellation', exact: true })).toHaveCount(
    0,
  );
});
