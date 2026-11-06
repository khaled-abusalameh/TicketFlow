import { test, expect } from '@playwright/test';
import AxeBuilder from '@axe-core/playwright';
import { mountApi, events, ORDER_ID } from './fixtures';
import { BookingManagement } from '../src/app/generated/models';
for (const language of ['en', 'ar']) {
  test(`partial seat review, uncertain retry, pending and confirmed refund in ${language}`, async ({
    page,
    context,
  }, info) => {
    await mountApi(context);
    let current: BookingManagement = {
      orderId: ORDER_ID,
      event: events[0],
      amount: 70,
      currency: 'JOD',
      status: 'Paid',
      canCancel: false,
      blockedReason: 'admitted',
      cancellation: null,
      seats: ['A01', 'A02'].map((label, i) => ({
        seatId: 'seat-' + i,
        label,
        tier: 'Stalls',
        amount: 35,
        currency: 'JOD',
      })),
      seatStatuses: [
        {
          seatId: 'seat-0',
          status: 'Admitted',
          canCancel: false,
          blockedReason: 'admitted',
          cancellation: null,
        },
        {
          seatId: 'seat-1',
          status: 'Paid',
          canCancel: true,
          blockedReason: null,
          cancellation: null,
        },
      ],
      refundedAmount: 0,
      refundPendingAmount: 0,
    };
    const keys: string[] = [];
    let complete = false;
    await context.route('**/api/v1/bookings**', async (route) => {
      const req = route.request();
      if (req.method() === 'POST') {
        expect(new URL(req.url()).pathname).toBe(
          `/api/v1/bookings/${ORDER_ID}/seats/seat-1/cancel`,
        );
        keys.push(req.headers()['idempotency-key']);
        if (keys.length === 1)
          return route.fulfill({ status: 503, json: { title: 'Uncertain response' } });
        expect(keys[1]).toBe(keys[0]);
        current = {
          ...current,
          refundPendingAmount: 35,
          seatStatuses: [
            current.seatStatuses![0],
            {
              seatId: 'seat-1',
              status: 'RefundPending',
              canCancel: false,
              blockedReason: 'closed',
              cancellation: {
                status: 'RefundPending',
                refundAmount: 35,
                currency: 'JOD',
                reason: req.postDataJSON().reason,
                requestedAt: new Date().toISOString(),
                completedAt: null,
                refundReference: null,
              },
            },
          ],
        };
      }
      if (complete && current.seatStatuses![1].cancellation) {
        const state = current.seatStatuses![1];
        current = {
          ...current,
          refundedAmount: 35,
          refundPendingAmount: 0,
          seatStatuses: [
            current.seatStatuses![0],
            {
              ...state,
              status: 'Refunded',
              cancellation: {
                ...state.cancellation!,
                status: 'Refunded',
                completedAt: new Date().toISOString(),
                refundReference: 'sim-seat-refund-fixture',
              },
            },
          ],
        };
      }
      return route.fulfill({
        json: new URL(req.url()).pathname.endsWith('/bookings') ? [current] : current,
      });
    });
    await page.addInitScript((lang) => localStorage.setItem('tf-language', lang), language);
    await page.setViewportSize({ width: language === 'ar' ? 390 : 1440, height: 1000 });
    await page.goto('/bookings/' + ORDER_ID);
    await expect(page.locator('#cancel-target')).toHaveValue('seat-1');
    await expect(page.locator('#cancel-target option')).toHaveCount(1);
    await page
      .locator('#cancel-reason')
      .fill(language === 'ar' ? 'شخص واحد ما بقدر يحضر' : 'One person cannot attend');
    await page
      .getByRole('button', {
        name: language === 'ar' ? 'مراجعة الإلغاء' : 'Review cancellation',
        exact: true,
      })
      .click();
    const dialog = page.getByRole('dialog');
    await expect(dialog).toContainText('A02');
    await expect(dialog).not.toContainText('A01');
    expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);
    await dialog.screenshot({ path: info.outputPath(`review-${language}.png`) });
    const confirm = dialog.getByRole('button', {
      name: language === 'ar' ? 'تأكيد الإلغاء' : 'Confirm cancellation',
      exact: true,
    });
    await confirm.click();
    await expect(dialog.getByRole('alert')).toBeVisible();
    await confirm.click();
    await expect(dialog).not.toBeVisible();
    await expect(page.locator('#cancel-target')).toHaveCount(0);
    complete = true;
    await expect(page.locator('.booking-detail')).toContainText('sim-seat-refund-fixture', {
      timeout: 12000,
    });
    await expect(page.locator('.booking-detail')).toContainText('A01');
    await expect(page.locator('.booking-detail')).toContainText(
      language === 'ar' ? 'تم تسجيل الدخول' : 'Entry recorded',
    );
    expect(keys).toHaveLength(2);
    expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(
      true,
    );
    await page.screenshot({ path: info.outputPath(`partial-${language}.png`), fullPage: true });
  });
}
