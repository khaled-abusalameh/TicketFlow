import { test, expect } from '@playwright/test';
import AxeBuilder from '@axe-core/playwright';
import { mountApi, EVENT_ID, ORDER_ID } from './fixtures';
const screens = [
  { name: 'discover', path: '/', selector: 'app-discover' },
  { name: 'event', path: '/events/' + EVENT_ID, selector: 'app-event' },
  { name: 'checkout', path: '/checkout/' + ORDER_ID, selector: 'app-checkout' },
  { name: 'tickets', path: '/tickets', selector: 'app-tickets' },
  { name: 'organizer', path: '/organizer', selector: 'app-organizer' },
  { name: 'login', path: '/login', selector: 'app-auth' },
  { name: 'register', path: '/register', selector: 'app-auth' },
];
const modes = [
  { name: 'desktop-light', width: 1440, language: 'en', theme: 'light' },
  { name: 'mobile-rtl-dark', width: 375, language: 'ar', theme: 'dark' },
  { name: 'desktop-dark', width: 1440, language: 'en', theme: 'dark' },
  { name: 'desktop-rtl-light', width: 1440, language: 'ar', theme: 'light' },
  { name: 'desktop-rtl-dark', width: 1440, language: 'ar', theme: 'dark' },
  { name: 'mobile-light', width: 375, language: 'en', theme: 'light' },
  { name: 'mobile-dark', width: 375, language: 'en', theme: 'dark' },
  { name: 'mobile-rtl-light', width: 375, language: 'ar', theme: 'light' },
];
for (const mode of modes)
  for (const screen of screens) {
    test(screen.name + ' / ' + mode.name, async ({ page, context }) => {
      test.setTimeout(60000);
      const errors: string[] = [];
      page.on('pageerror', (error) => errors.push(error.message));
      page.on('console', (message) => {
        if (message.type() === 'error' && /NG\d+|^ERROR/.test(message.text()))
          errors.push(message.text());
      });
      await mountApi(context, { signedIn: screen.name !== 'login' && screen.name !== 'register' });
      await page.setViewportSize({ width: mode.width, height: 1000 });
      await page.addInitScript(({ language, theme }) => {
        localStorage.setItem('tf-language', language);
        localStorage.setItem('tf-theme', theme);
      }, mode);
      await page.goto(screen.path);
      await expect(page.locator(screen.selector)).toBeVisible();
      await expect(page.locator('html')).toHaveAttribute('lang', mode.language);
      if (screen.name === 'discover') await expect(page.locator('.event-row')).toHaveCount(3);
      if (screen.name === 'event') {
        await expect(page.getByRole('gridcell')).toHaveCount(500);
        await page.getByRole('gridcell', { name: /^A01,/ }).click();
      }
      if (screen.name === 'checkout') await expect(page.locator('.ticket')).toBeVisible();
      if (screen.name === 'tickets') await expect(page.locator('app-qr img')).toBeVisible();
      if (screen.name === 'organizer') await expect(page.locator('.kpis')).toBeVisible();
      await page.evaluate(() => document.fonts.ready);
      expect(
        await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth),
      ).toBe(true);
      const result = await new AxeBuilder({ page })
        .withTags(['wcag2a', 'wcag2aa', 'wcag21aa'])
        .analyze();
      await page.screenshot({
        path: '../docs/design/screenshots/' + screen.name + '-' + mode.name + '.png',
        fullPage: true,
      });
      expect(
        result.violations.map((v) => ({
          id: v.id,
          nodes: v.nodes.map((n) => ({ target: n.target, summary: n.failureSummary })),
        })),
      ).toEqual([]);
      expect(errors).toEqual([]);
    });
  }
