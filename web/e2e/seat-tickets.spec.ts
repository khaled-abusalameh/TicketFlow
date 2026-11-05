import { test, expect } from '@playwright/test';
import AxeBuilder from '@axe-core/playwright';
import { mountApi, events, ORDER_ID } from './fixtures';
for (const language of ['en', 'ar']) {
  test(`independent seat cards, PDF downloads and live admission status in ${language}`, async ({
    page,
    context,
  }, info) => {
    await mountApi(context);
    let admitted = false;
    const seats = [
      '11111111-1111-4111-8111-111111111111',
      '22222222-2222-4222-8222-222222222222',
    ].map((seatId, i) => ({
      seatId,
      label: 'A0' + (i + 1),
      tier: 'Stalls',
      amount: 35,
      currency: 'JOD',
      ready: true,
      qrPayload:
        'TF2.' +
        ORDER_ID.replaceAll('-', '') +
        '.' +
        seatId.replaceAll('-', '') +
        '.' +
        'A'.repeat(64),
      admittedAt: null,
    }));
    await context.route('**/api/v1/tickets', (route) =>
      route.fulfill({
        json: [
          {
            orderId: ORDER_ID,
            event: events[0],
            seatLabel: 'A01, A02',
            tier: 'Stalls',
            amount: 70,
            currency: 'JOD',
            ready: true,
            qrPayload: null,
            seats,
            seatTickets: seats.map((s, i) => ({
              ...s,
              admittedAt: admitted && i === 0 ? new Date().toISOString() : null,
            })),
          },
        ],
      }),
    );
    const downloads: string[] = [];
    await context.route('**/api/v1/tickets/**/download', (route) => {
      downloads.push(new URL(route.request().url()).pathname);
      return route.fulfill({ contentType: 'application/pdf', body: '%PDF-1.7 fixture' });
    });
    await page.addInitScript((lang) => localStorage.setItem('tf-language', lang), language);
    await page.setViewportSize({ width: language === 'ar' ? 390 : 1440, height: 1000 });
    await page.goto('/tickets');
    const cards = page.locator('.ticket-item');
    await expect(cards).toHaveCount(2);
    await expect(cards.nth(0).locator('.seat-number')).toHaveText('A01');
    await expect(cards.nth(1).locator('.seat-number')).toHaveText('A02');
    await expect(page.locator('app-qr img')).toHaveCount(2);
    expect(await cards.nth(0).locator('app-qr img').getAttribute('src')).not.toBe(
      await cards.nth(1).locator('app-qr img').getAttribute('src'),
    );
    const pending = page.waitForEvent('download');
    await cards
      .nth(1)
      .getByRole('button', {
        name: language === 'ar' ? 'تنزيل التذكرة PDF' : 'Download ticket PDF',
        exact: true,
      })
      .click();
    await pending;
    expect(downloads[0]).toContain('/seats/' + seats[1].seatId + '/download');
    const bundle = page.waitForEvent('download');
    await page
      .getByRole('button', {
        name:
          language === 'ar' ? 'تنزيل ملف الحجز (كل المقاعد)' : 'Download booking PDF (all seats)',
        exact: true,
      })
      .click();
    await bundle;
    expect(downloads[1]).toBe('/api/v1/tickets/' + ORDER_ID + '/download');
    admitted = true;
    await expect(cards.nth(0).locator('.badge')).toHaveText(
      language === 'ar' ? 'تم تسجيل الدخول' : 'Entry recorded',
    );
    await expect(cards.nth(1).locator('.badge')).toHaveText(
      language === 'ar' ? '✓ جاهزة' : '✓ Ready',
    );
    expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);
    expect(
      await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth),
    ).toBeTruthy();
    await page.screenshot({
      path: info.outputPath('independent-' + language + '.png'),
      fullPage: true,
    });
  });
}
