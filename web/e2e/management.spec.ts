import { test, expect } from '@playwright/test';
import AxeBuilder from '@axe-core/playwright';
import { mountApi } from './fixtures';
import type { HallView, VenueView } from '../src/app/generated/models';

for (const locale of ['en', 'ar'] as const) {
  for (const mobile of [false, true]) {
    test(`venue administration ${locale} ${mobile ? 'mobile' : 'desktop'} has usable forms and accessible layout`, async ({
      page,
      context,
    }, info) => {
      await mountApi(context);
      await page.setViewportSize({ width: mobile ? 390 : 1440, height: 1000 });
      const venues: VenueView[] = [];
      const halls: HallView[] = [];
      await context.route('**/api/v1/management/**', async (route) => {
        const request = route.request(),
          path = new URL(request.url()).pathname,
          method = request.method();
        if (path.endsWith('/access'))
          return route.fulfill({
            json: { administrator: true, venueManager: false, organizer: true },
          });
        if (path.endsWith('/users'))
          return route.fulfill({
            json: Array.from({ length: 50 }, (_, i) => ({
              id: String(i),
              email: `account-${i}@example.test`,
              displayName: `Account ${i}`,
              permission: 'Customer',
            })),
          });
        if (path.endsWith('/audit') || path.endsWith('/members'))
          return route.fulfill({ json: [] });
        if (path.endsWith('/venues')) {
          if (method === 'POST') {
            const body = request.postDataJSON();
            const venue = {
              id: '11111111-2222-4333-8444-555555555555',
              ...body,
              active: true,
              canManage: true,
            };
            venues.push(venue);
            return route.fulfill({ json: venue });
          }
          return route.fulfill({ json: venues });
        }
        if (path.endsWith('/halls')) {
          if (method === 'POST') {
            const body = request.postDataJSON();
            const hall = {
              ...body,
              id: '22222222-2222-4333-8444-555555555555',
              venueId: venues[0].id,
              revision: 1,
              active: true,
            };
            halls.push(hall);
            return route.fulfill({ json: hall });
          }
          return route.fulfill({ json: halls });
        }
        if (method === 'PUT' && path.includes('/halls/')) {
          Object.assign(halls[0], request.postDataJSON(), { revision: 2 });
          return route.fulfill({ json: halls[0] });
        }
        return route.fulfill({ json: {} });
      });
      await page.goto('/management');
      if (locale === 'ar') await page.getByRole('button', { name: 'Switch to Arabic' }).click();
      if (mobile)
        await page
          .getByRole('button', { name: locale === 'ar' ? 'تغيير المظهر' : 'Toggle dark theme' })
          .click();
      await page
        .getByLabel(locale === 'ar' ? 'اسم المسرح' : 'Venue name', { exact: true })
        .fill('مسرح عمّان');
      await page
        .getByLabel(locale === 'ar' ? 'العنوان' : 'Address', { exact: true })
        .fill('Abdali, Amman');
      await page
        .getByRole('button', { name: locale === 'ar' ? 'حفظ المسرح' : 'Save venue', exact: true })
        .click();
      await expect(
        page.getByRole('heading', {
          name: locale === 'ar' ? 'تفاصيل المسرح' : 'Venue details',
          exact: true,
        }),
      ).toBeVisible();
      await page
        .getByLabel(locale === 'ar' ? 'اسم القاعة' : 'Hall name', { exact: true })
        .fill('Main hall');
      await page
        .getByLabel(locale === 'ar' ? 'عدد الصفوف (١–٢٦)' : 'Rows (1–26)', { exact: true })
        .fill('2');
      await page
        .getByLabel(locale === 'ar' ? 'مقاعد الصف (١–٤٠)' : 'Seats per row (1–40)', { exact: true })
        .fill('3');
      await page
        .getByRole('button', { name: locale === 'ar' ? 'حفظ القاعة' : 'Save hall', exact: true })
        .click();
      await expect(
        page.getByRole('button', {
          name: locale === 'ar' ? 'تعديل المخطط' : 'Edit layout',
          exact: true,
        }),
      ).toBeVisible();
      expect(halls[0].rows * halls[0].columns).toBe(6);
      await page
        .getByRole('button', {
          name: locale === 'ar' ? 'تعديل المخطط' : 'Edit layout',
          exact: true,
        })
        .click();
      await page
        .getByLabel(locale === 'ar' ? 'مقاعد الصف (١–٤٠)' : 'Seats per row (1–40)', { exact: true })
        .fill('4');
      await page
        .getByRole('button', { name: locale === 'ar' ? 'حفظ القاعة' : 'Save hall', exact: true })
        .click();
      await expect.poll(() => halls[0].revision).toBe(2);
      expect(
        await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth),
      ).toBeTruthy();
      expect(
        (await page
          .getByRole('button', { name: locale === 'ar' ? 'مسرح جديد' : 'New venue', exact: true })
          .boundingBox())!.height,
      ).toBeLessThan(100);
      const accounts = page.getByRole('list', {
        name: locale === 'ar' ? 'الحسابات المسجّلة' : 'Registered accounts',
      });
      await expect(accounts).toHaveAttribute('tabindex', '0');
      expect(await accounts.evaluate((el) => el.scrollHeight > el.clientHeight)).toBeTruthy();
      expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);
      await page.screenshot({
        path: info.outputPath(`venues-${locale}-${mobile ? 'mobile' : 'desktop'}.png`),
        fullPage: true,
      });
    });
  }
}

test('customer sees access instructions and no management mutation forms', async ({
  page,
  context,
}) => {
  await mountApi(context, { role: 'Customer' });
  await context.route('**/api/v1/management/**', (route) =>
    route.fulfill({
      json: route.request().url().endsWith('/access')
        ? { administrator: false, venueManager: false, organizer: false }
        : [],
    }),
  );
  await page.goto('/management');
  await expect(
    page.getByRole('heading', { name: 'Your customer account is ready.' }),
  ).toBeVisible();
  await expect(page.getByRole('button', { name: 'Save venue' })).toHaveCount(0);
});
