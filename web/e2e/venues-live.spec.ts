import { test, expect } from '@playwright/test';
import { randomUUID } from 'node:crypto';
import { writeFile } from 'node:fs/promises';
import { approveFixture } from './venue-fixture';
import type { Dashboard } from '../src/app/generated/models';

test('real administrator, scoped manager and organizer create a hall-backed event without cross-venue access', async ({
  browser,
  request,
  baseURL,
}, info) => {
  test.setTimeout(180000);
  const suffix = randomUUID(),
    password = 'Venue workflow verification 2026!';
  const accounts: Record<string, { id: string; email: string }> = {};
  for (const role of ['admin', 'manager', 'organizer', 'outsider']) {
    const email = `venue-${role}-${suffix}@example.test`;
    const response = await request.post('/api/v1/auth/register', {
      data: { email, password, displayName: `Venue ${role}`, organizer: true },
    });
    expect(response.status()).toBe(200);
    const session = await response.json();
    expect(session.user.role).toBe('Customer');
    accounts[role] = { id: session.user.id, email };
  }
  const admin = await approveFixture(
    request,
    accounts['admin'].id,
    accounts['admin'].email,
    password,
  );
  const adminContext = await browser.newContext({
    baseURL,
    storageState: await request.storageState(),
    viewport: { width: 1440, height: 1000 },
  });
  const adminPage = await adminContext.newPage();
  adminPage.setDefaultTimeout(15000);
  let organizerContext;
  try {
    await adminPage.goto('/management');
    await expect(adminPage.getByRole('heading', { name: 'People & permissions' })).toBeVisible();
    for (const [role, permission] of [
      ['manager', 'VenueManager'],
      ['organizer', 'Organizer'],
    ]) {
      await adminPage.getByLabel('Registered email', { exact: true }).fill(accounts[role].email);
      await adminPage
        .getByRole('combobox', { name: 'Account permission', exact: true })
        .selectOption({ label: permission === 'VenueManager' ? 'Venue manager' : 'Organizer' });
      await adminPage.getByRole('button', { name: 'Apply permission', exact: true }).click();
      await expect(
        adminPage.getByRole('status').filter({ hasText: 'Saved successfully.' }),
      ).toBeVisible();
      await expect(
        adminPage.getByRole('button', { name: 'Apply permission', exact: true }),
      ).toBeEnabled();
    }
    await adminPage
      .getByLabel('Venue name', { exact: true })
      .fill('Live venue ' + suffix.slice(0, 8));
    await adminPage.getByLabel('Address', { exact: true }).fill('Amman');
    const venueResponse = adminPage.waitForResponse(
      (r) => r.url().endsWith('/management/venues') && r.request().method() === 'POST',
    );
    await adminPage.getByRole('button', { name: 'Save venue', exact: true }).click();
    expect((await venueResponse).status()).toBe(200);
    const persistedVenues = await (
      await request.get('/api/v1/management/venues', {
        headers: { Authorization: `Bearer ${admin.accessToken}` },
      })
    ).json();
    const venue = persistedVenues.find(
      (v: { name: string }) => v.name === 'Live venue ' + suffix.slice(0, 8),
    );
    expect(venue).toBeDefined();
    await adminPage.getByLabel('Member email', { exact: true }).fill(accounts['manager'].email);
    await adminPage
      .getByRole('combobox', { name: 'Venue permission', exact: true })
      .selectOption({ label: 'Venue manager' });
    await adminPage.getByRole('button', { name: 'Assign to venue', exact: true }).click();
    await expect(
      adminPage.getByText(accounts['manager'].email.toUpperCase(), { exact: true }).last(),
    ).toBeVisible();
    const login = await request.post('/api/v1/auth/login', {
      data: { email: accounts['manager'].email, password },
    });
    expect(login.status()).toBe(200);
    const managerHeaders = { Authorization: `Bearer ${(await login.json()).accessToken}` };
    const hallResponse = await request.post(`/api/v1/management/venues/${venue.id}/halls`, {
      headers: managerHeaders,
      data: { name: 'Live hall', rows: 2, columns: 3, tier: 'General', revision: 0 },
    });
    expect(hallResponse.status()).toBe(200);
    const hall = await hallResponse.json();
    expect(
      (
        await request.put(`/api/v1/management/venues/${venue.id}/members`, {
          headers: managerHeaders,
          data: { email: accounts['organizer'].email, permission: 'Organizer' },
        })
      ).status(),
    ).toBe(200);
    expect(
      (
        await request.put('/api/v1/management/permissions', {
          headers: managerHeaders,
          data: { email: accounts['manager'].email, permission: 'Administrator' },
        })
      ).status(),
    ).toBe(403);
    const strangerVenue = await request.post('/api/v1/management/venues', {
      headers: { Authorization: `Bearer ${admin.accessToken}` },
      data: { name: 'Unassigned venue', address: 'Amman' },
    });
    const other = await strangerVenue.json();
    expect(
      (
        await request.get(`/api/v1/management/venues/${other.id}/halls`, {
          headers: managerHeaders,
        })
      ).status(),
    ).toBe(403);
    const organizerLogin = await request.post('/api/v1/auth/login', {
      data: { email: accounts['organizer'].email, password },
    });
    expect(organizerLogin.status()).toBe(200);
    const organizer = await organizerLogin.json();
    organizerContext = await browser.newContext({
      baseURL,
      storageState: await request.storageState(),
      viewport: { width: 1280, height: 1000 },
    });
    const page = await organizerContext.newPage();
    await page.goto('/management');
    await page
      .getByRole('button', { name: new RegExp('Live venue ' + suffix.slice(0, 8)) })
      .click();
    await expect(page.getByRole('heading', { name: 'People & permissions' })).toHaveCount(0);
    await expect(page.getByRole('button', { name: 'Save hall', exact: true })).toHaveCount(0);
    await page.getByRole('combobox', { name: 'Hall', exact: true }).selectOption({ index: 1 });
    await page.getByLabel('Event title', { exact: true }).fill('Live hall event');
    const start = new Date(Date.now() + 40 * 86400000);
    const end = new Date(start.getTime() + 7200000);
    const local = (d: Date) =>
      new Date(d.getTime() - d.getTimezoneOffset() * 60000).toISOString().slice(0, 16);
    await page.getByLabel('Starts at', { exact: true }).fill(local(start));
    await page.getByLabel('Ends at', { exact: true }).fill(local(end));
    const eventResponse = page.waitForResponse(
      (r) => r.url().endsWith('/management/events') && r.request().method() === 'POST',
    );
    await page.getByRole('button', { name: 'Save event draft', exact: true }).click();
    const response = await eventResponse;
    expect(response.status()).toBe(200);
    const organizerHeaders = { Authorization: `Bearer ${organizer.accessToken}` };
    await expect(page.getByRole('status').filter({ hasText: 'Saved successfully.' })).toBeVisible();
    const dashboardResponse = await request.get('/api/v1/organizer/dashboard', {
      headers: organizerHeaders,
    });
    expect(dashboardResponse.status()).toBe(200);
    const dashboard: Dashboard = await dashboardResponse.json();
    const created = dashboard.events.find((entry) => entry.event.title === 'Live hall event');
    expect(created).toBeDefined();
    const event = created!.event;

    expect(
      (
        await request.post(`/api/v1/organizer/events/${event.id}/publish`, {
          headers: organizerHeaders,
        })
      ).status(),
    ).toBe(200);
    const before = await (await request.get(`/api/v1/events/${event.id}/seats`)).json();
    expect(before.seats).toHaveLength(6);
    expect(
      (
        await request.put(`/api/v1/management/venues/${venue.id}/halls/${hall.id}`, {
          headers: managerHeaders,
          data: {
            name: hall.name,
            rows: 3,
            columns: 4,
            tier: 'Premium',
            revision: hall.revision,
            active: true,
          },
        })
      ).status(),
    ).toBe(200);
    const after = await (await request.get(`/api/v1/events/${event.id}/seats`)).json();
    expect(after.seats).toHaveLength(6);
    expect(after.seats.every((s: { tier: string }) => s.tier === 'General')).toBeTruthy();
    expect(
      (
        await request.delete(
          `/api/v1/management/venues/${venue.id}/members/${accounts['organizer'].id}`,
          { headers: managerHeaders },
        )
      ).status(),
    ).toBe(200);
    expect(
      (
        await request.post('/api/v1/management/events', {
          headers: organizerHeaders,
          data: {
            hallId: hall.id,
            hallRevision: 2,
            slug: 'revoked-' + suffix,
            title: 'Denied',
            startsAt: new Date(start.getTime() + 86400000).toISOString(),
            endsAt: new Date(end.getTime() + 86400000).toISOString(),
            amount: 35,
            currency: 'JOD',
          },
        })
      ).status(),
    ).toBe(403);
    await adminPage
      .getByRole('button', { name: new RegExp('Live venue ' + suffix.slice(0, 8)) })
      .click();
    await expect(adminPage.getByText(/Revision 2/)).toBeVisible();
    await adminPage.locator('.venue-layout').screenshot({
      path: info.outputPath('live-venue-admin.png'),
      mask: [adminPage.locator('.venue-layout .email')],
      maskColor: '#8b8277',
    });
    await writeFile(
      info.outputPath('venue-proof.json'),
      JSON.stringify(
        {
          venueId: venue.id,
          hallId: hall.id,
          eventId: event.id,
          originalSeats: 6,
          revisedHallSeats: 12,
          eventSeatsAfterRevision: after.seats.length,
          crossVenueDenied: true,
          privilegeEscalationDenied: true,
          revokedOrganizerDenied: true,
          publicRegistrationPrivileged: false,
        },
        null,
        2,
      ),
    );
  } finally {
    await adminContext.close().catch(() => {});
    if (organizerContext) await organizerContext.close().catch(() => {});
  }
});
