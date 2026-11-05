import { test, expect } from '@playwright/test';
import AxeBuilder from '@axe-core/playwright';
import QRCode from 'qrcode';
import { mountApi, events, EVENT_ID, ORDER_ID } from './fixtures';
const code = 'TF2.' + ORDER_ID.replaceAll('-', '') + '.11111111111141118111111111111111.' + 'A'.repeat(64);
for (const language of ['en', 'ar']) {
  test(`QR image preview, first admission and reuse rejection in ${language}`, async ({
    page,
    context,
  }, info) => {
    await mountApi(context);
    let used = false;
    let admissions = 0;
    await context.route('**/api/v1/gate/**', async (route) => {
      const path = new URL(route.request().url()).pathname;
      if (path.endsWith('/events')) return route.fulfill({ json: [events[0]] });
      const item = {
        orderId: ORDER_ID,
        event: events[0],
        seats: ['A01'],
        status: used ? 'AlreadyUsed' : 'Ready',
        admittedAt: used ? new Date().toISOString() : null,
        admittedBy: used ? 'Gate operator' : null,
      };
      if (path.endsWith('/admissions')) return route.fulfill({ json: used ? [item] : [] });
      expect(route.request().postDataJSON().code).toBe(code);
      if (path.endsWith('/admit')) {
        admissions++;
        used = true;
        return route.fulfill({
          json: {
            ...item,
            status: 'Admitted',
            admittedAt: new Date().toISOString(),
            admittedBy: 'Gate operator',
          },
        });
      }
      return route.fulfill({ json: item });
    });
    await page.setViewportSize({ width: language === 'ar' ? 390 : 1440, height: 1000 });
    await page.addInitScript((lang) => localStorage.setItem('tf-language', lang), language);
    await page.goto('/gate');
    await page.getByRole('combobox').selectOption(EVENT_ID);
    const image = await QRCode.toBuffer(code, { width: 500, margin: 4 });
    await page
      .locator('input[type=file]')
      .setInputFiles({ name: 'fixture.png', mimeType: 'image/png', buffer: image });
    await expect(
      page.getByRole('heading', { name: language === 'ar' ? 'جاهزة للتأكيد' : 'Ready to confirm' }),
    ).toBeVisible();
    expect(admissions).toBe(0);
    expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);
    expect(
      await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth),
    ).toBeTruthy();
    await page
      .getByRole('button', {
        name: language === 'ar' ? 'تأكيد دخول المقعد' : 'Confirm seat entry',
      })
      .click();
    await expect(
      page.getByRole('heading', {
        name: language === 'ar' ? 'تم تسجيل الدخول' : 'ENTRY RECORDED',
        exact: true,
      }),
    ).toBeVisible();
    await expect(page.locator('.history-entry')).toHaveCount(1);
    await page
      .locator('.result-panel')
      .screenshot({ path: info.outputPath('admitted-' + language + '.png') });
    await page
      .getByRole('button', { name: language === 'ar' ? 'التذكرة التالية' : 'Next ticket' })
      .click();
    await page.getByRole('textbox').fill(code);
    await page
      .getByRole('button', {
        name: language === 'ar' ? 'فحص التذكرة' : 'Inspect ticket',
        exact: true,
      })
      .click();
    await expect(
      page.getByRole('heading', {
        name: language === 'ar' ? 'مستخدمة سابقًا — الدخول مرفوض' : 'ALREADY USED — ENTRY REFUSED',
      }),
    ).toBeVisible();
    expect(admissions).toBe(1);
    await expect(
      page.getByRole('button', {
        name: language === 'ar' ? 'تأكيد دخول المقعد' : 'Confirm seat entry',
      }),
    ).toHaveCount(0);
  });
}

test('camera denial offers alternatives and an uncertain admission retries the same key', async ({
  page,
  context,
}) => {
  await mountApi(context);
  await page.addInitScript(() => {
    navigator.mediaDevices.getUserMedia = async () => {
      throw new DOMException('Denied', 'NotAllowedError');
    };
  });
  const keys: string[] = [];
  await context.route('**/api/v1/gate/**', async (route) => {
    const path = new URL(route.request().url()).pathname;
    if (path.endsWith('/events')) return route.fulfill({ json: [events[0]] });
    if (path.endsWith('/admissions')) return route.fulfill({ json: [] });
    const item = {
      orderId: ORDER_ID,
      event: events[0],
      seats: ['A01'],
      status: 'Ready',
      admittedAt: null,
      admittedBy: null,
    };
    if (path.endsWith('/admit')) {
      keys.push(route.request().headers()['idempotency-key']);
      if (keys.length === 1)
        return route.fulfill({ status: 503, json: { title: 'Temporary interruption' } });
      return route.fulfill({
        json: {
          ...item,
          status: 'Replay',
          admittedAt: new Date().toISOString(),
          admittedBy: 'Gate operator',
        },
      });
    }
    return route.fulfill({ json: item });
  });
  await page.goto('/gate');
  await page.getByRole('combobox').selectOption(EVENT_ID);
  await page.getByRole('button', { name: 'Start camera' }).click();
  await expect(page.getByRole('alert')).toContainText('Camera unavailable');
  await page.getByRole('textbox').fill(code);
  await page.getByRole('button', { name: 'Inspect ticket', exact: true }).click();
  await page.getByRole('button', { name: 'Confirm seat entry' }).click();
  await expect(page.getByRole('alert')).toContainText('Do not let the group in');
  await page.getByRole('button', { name: 'Confirm seat entry' }).click();
  await expect(
    page.getByRole('heading', { name: 'ALREADY RECORDED — DO NOT ADMIT AGAIN' }),
  ).toBeVisible();
  expect(keys).toHaveLength(2);
  expect(keys[0]).toBe(keys[1]);
});

test('camera frames decode QR locally and camera tracks stop after preview', async ({
  page,
  context,
}) => {
  await mountApi(context);
  const picture = await QRCode.toDataURL(code, { width: 500, margin: 4 });
  await page.addInitScript((source) => {
    navigator.mediaDevices.getUserMedia = async () => {
      const image = new Image();
      image.src = source;
      await image.decode();
      const canvas = document.createElement('canvas');
      canvas.width = 500;
      canvas.height = 500;
      const ctx = canvas.getContext('2d')!;
      const stream = canvas.captureStream(10);
      const track = stream.getVideoTracks()[0];
      (globalThis as unknown as { gateTestTrack: MediaStreamTrack }).gateTestTrack = track;
      const timer = setInterval(() => {
        if (track.readyState === 'ended') clearInterval(timer);
        else ctx.drawImage(image, 0, 0);
      }, 100);
      return stream;
    };
  }, picture);
  await context.route('**/api/v1/gate/**', async (route) => {
    const path = new URL(route.request().url()).pathname;
    if (path.endsWith('/events')) return route.fulfill({ json: [events[0]] });
    if (path.endsWith('/admissions')) return route.fulfill({ json: [] });
    expect(route.request().postDataJSON().code).toBe(code);
    return route.fulfill({
      json: {
        orderId: ORDER_ID,
        event: events[0],
        seats: ['A01'],
        status: 'Ready',
        admittedAt: null,
        admittedBy: null,
      },
    });
  });
  await page.goto('/gate');
  await page.getByRole('combobox').selectOption(EVENT_ID);
  await page.getByRole('button', { name: 'Start camera' }).click();
  await expect(page.getByRole('heading', { name: 'Ready to confirm' })).toBeVisible();
  await expect(page.locator('video')).toBeHidden();
  expect(
    await page.evaluate(
      () => (globalThis as unknown as { gateTestTrack: MediaStreamTrack }).gateTestTrack.readyState,
    ),
  ).toBe('ended');
});
