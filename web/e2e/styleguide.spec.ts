import { test, expect } from '@playwright/test';
import AxeBuilder from '@axe-core/playwright';
for (const mode of [
  { name: 'desktop-light', width: 1440, language: 'en', theme: 'light' },
  { name: 'mobile-rtl-dark', width: 375, language: 'ar', theme: 'dark' },
]) {
  test('styleguide ' + mode.name, async ({ page }) => {
    const errors: string[] = [];
    page.on('pageerror', (e) => errors.push(e.message));
    await page.setViewportSize({ width: mode.width, height: 1000 });
    await page.addInitScript(({ language, theme }) => {
      localStorage.setItem('tf-language', language);
      localStorage.setItem('tf-theme', theme);
    }, mode);
    await page.goto('/styleguide');
    await expect(page.locator('html')).toHaveAttribute('lang', mode.language);
    await page.evaluate(() => document.fonts.ready);
    expect(
      await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth),
    ).toBeTruthy();
    const results = await new AxeBuilder({ page })
      .withTags(['wcag2a', 'wcag2aa', 'wcag21aa'])
      .analyze();
    expect(results.violations).toEqual([]);
    expect(errors).toEqual([]);
    await page.screenshot({
      path: '../docs/design/screenshots/styleguide-' + mode.name + '.png',
      fullPage: true,
    });
  });
}
