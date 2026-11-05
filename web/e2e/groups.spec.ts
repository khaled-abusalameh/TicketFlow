import { test, expect } from '@playwright/test';
import AxeBuilder from '@axe-core/playwright';
import { mountApi, EVENT_ID } from './fixtures';

for (const language of ['en', 'ar']) {
  test(`group selection, checkout and one ticket in ${language}`, async ({ page, context }) => {
    const state = await mountApi(context, { emptyTickets: true });
    await page.setViewportSize({ width: language === 'ar' ? 390 : 1440, height: 1000 });
    await page.addInitScript((lang) => localStorage.setItem('tf-language', lang), language);
    await page.goto('/events/' + EVENT_ID);
    const first = page.getByRole('gridcell', { name: /^A01,/ });
    await first.focus();
    await page.keyboard.press('Enter');
    await page.keyboard.press('Enter');
    await expect(first).toHaveAttribute('aria-selected', 'false');
    await first.click();
    await page.getByRole('gridcell', { name: /^A05,/ }).click();
    await expect(page.locator('[role=gridcell][aria-selected=true]')).toHaveCount(2);
    await page.locator('.selection-panel button.primary, aside button.primary').click();
    await expect(page).toHaveURL(/checkout/);
    await expect(page.locator('.booking-lines li')).toHaveCount(2);
    await expect(page.locator('.total')).toContainText(language === 'ar' ? '٩٦' : '96');
    expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);
    expect(
      await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth),
    ).toBeTruthy();
    await page
      .getByRole('button', {
        name: language === 'ar' ? 'تأكيد الدفع التجريبي' : 'Confirm demo payment',
      })
      .click();
    await page
      .getByRole('link', { name: language === 'ar' ? 'روح على تذاكري' : 'Go to my tickets' })
      .click();
    await expect(page.locator('app-qr img')).toHaveCount(1);
    await expect(page.locator('.ticket.group')).toContainText('A01, A05');
    expect(state.paid).toBe(1);
    expect(
      state.seats
        .get(EVENT_ID)!
        .filter((s) => ['A01', 'A05'].includes(s.label))
        .every((s) => s.status === 'Sold'),
    ).toBeTruthy();
  });
}

test('selection caps at ten without silently changing the chosen group', async ({
  page,
  context,
}) => {
  const state = await mountApi(context);
  await page.goto('/events/' + EVENT_ID);
  const seats = state.seats
    .get(EVENT_ID)!
    .filter((s) => s.status === 'Available')
    .slice(0, 11);
  for (const seat of seats) await page.locator(`[data-seat-id="${seat.id}"]`).click();
  await expect(page.locator('[role=gridcell][aria-selected=true]')).toHaveCount(10);
  await expect(page.getByRole('alert')).toContainText('10');
  expect(state.holds).toBe(0);
});
