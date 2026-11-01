import { test, expect } from '@playwright/test';
import { mountApi } from './fixtures';

for (const language of ['en', 'ar']) {
  test(
    'one selected ticket prints on white paper from dark mode / ' + language,
    async ({ page, context }) => {
      await mountApi(context);
      await page.setViewportSize({ width: 794, height: 1123 });
      await page.addInitScript((language) => {
        localStorage.setItem('tf-language', language);
        localStorage.setItem('tf-theme', 'dark');
        window.print = () => {
          document.body.dataset['printedCount'] = String(
            document.querySelectorAll('.print-target').length,
          );
        };
      }, language);
      await page.goto('/tickets');
      await expect(page.locator('app-qr img')).toBeVisible();
      await page
        .getByRole('button', {
          name: language === 'en' ? 'Print ticket / Save PDF' : 'طباعة التذكرة / حفظ PDF',
          exact: true,
        })
        .click();
      await expect(page.locator('body')).toHaveAttribute('data-printed-count', '1');
      await page.emulateMedia({ media: 'print' });
      await page
        .locator('.ticket-item')
        .first()
        .evaluate((element) => element.classList.add('print-target'));
      await expect(page.locator('.site-header')).toBeHidden();
      await expect(page.locator('.site-footer')).toBeHidden();
      await expect(page.locator('.ticket-actions')).toBeHidden();
      await expect(page.locator('app-qr img')).toBeVisible();
      expect(
        await page
          .locator('html')
          .evaluate((element) => getComputedStyle(element).getPropertyValue('--paper').trim()),
      ).toBe('#fff');
      await page.screenshot({
        path: '../docs/design/screenshots/ticket-print-' + language + '.png',
        fullPage: true,
      });
    },
  );
}
