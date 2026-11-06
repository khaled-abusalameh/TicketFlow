import { test, expect } from '@playwright/test';
import { randomUUID } from 'node:crypto';
import { writeFile } from 'node:fs/promises';
import { approveFixture, createHallEvent } from './venue-fixture';
test('real event cancellation preserves prior refund and closes all sales and admission', async ({
  page,
  request,
}, info) => {
  test.setTimeout(180000);
  const suffix = randomUUID(),
    password = 'Event cancellation fixture 2026!';
  const email = `event-admin-${suffix}@example.test`;
  const reg = await request.post('/api/v1/auth/register', {
    data: { email, password, displayName: 'Event cancellation admin' },
  });
  expect(reg.status()).toBe(200);
  const admin = await approveFixture(request, (await reg.json()).user.id, email, password);
  const headers = { Authorization: `Bearer ${admin.accessToken}` };
  const created = await createHallEvent(
    request,
    headers,
    'event-cancel-' + suffix,
    'Event cancellation proof',
    1,
    4,
  );
  expect(created.status()).toBe(200);
  const event = await created.json();
  expect(
    (await request.post(`/api/v1/organizer/events/${event.id}/publish`, { headers })).status(),
  ).toBe(200);
  const buyer = await request.post('/api/v1/auth/register', {
    data: { email: `event-buyer-${suffix}@example.test`, password, displayName: 'Event buyer' },
  });
  expect(buyer.status()).toBe(200);
  const buyerHeaders = { Authorization: `Bearer ${(await buyer.json()).accessToken}` };
  const inventory = await (await request.get(`/api/v1/events/${event.id}/seats`)).json();
  const seats = inventory.seats;
  const held = await request.post(`/api/v1/events/${event.id}/group-holds`, {
    headers: { ...buyerHeaders, 'Idempotency-Key': randomUUID() },
    data: { seatIds: [seats[0].id, seats[1].id] },
  });
  expect(held.status()).toBe(201);
  const order = await held.json();
  expect(
    (
      await request.post(`/api/v1/orders/${order.orderId}/payment`, {
        headers: { ...buyerHeaders, 'Idempotency-Key': randomUUID() },
      })
    ).status(),
  ).toBe(200);
  let code = '';
  await expect
    .poll(
      async () => {
        const tickets = await (
          await request.get('/api/v1/tickets', { headers: buyerHeaders })
        ).json();
        code =
          tickets
            .find((t: { orderId: string }) => t.orderId === order.orderId)
            ?.seatTickets?.find((t: { seatId: string }) => t.seatId === seats[1].id)?.qrPayload ||
          '';
        return !!code;
      },
      { timeout: 30000 },
    )
    .toBe(true);
  expect(
    (
      await request.post(`/api/v1/bookings/${order.orderId}/seats/${seats[0].id}/cancel`, {
        headers: { ...buyerHeaders, 'Idempotency-Key': randomUUID() },
        data: { reason: 'One guest cancelled earlier' },
      })
    ).status(),
  ).toBe(200);
  const pending = await request.post(`/api/v1/events/${event.id}/holds`, {
    headers: { ...buyerHeaders, 'Idempotency-Key': randomUUID() },
    data: { seatId: seats[2].id },
  });
  expect(pending.status()).toBe(201);
  const unpaid = await pending.json();
  expect(
    (
      await request.post(`/api/v1/event-cancellations/${event.id}`, {
        headers: { ...buyerHeaders, 'Idempotency-Key': randomUUID() },
        data: { reason: 'Customer has no permission' },
      })
    ).status(),
  ).toBe(404);
  await page.goto('/login');
  await page.locator('#email').fill(email);
  await page.locator('#password').fill(password);
  await page.getByRole('button', { name: 'Sign in', exact: true }).click();
  await expect(page).not.toHaveURL(/login/);
  await page.goto(`/event-cancellations?event=${event.id}`);
  await expect(
    page.getByRole('heading', { name: 'Event cancellation proof', exact: true }),
  ).toBeVisible();
  await page.getByRole('button', { name: 'Review cancellation', exact: true }).click();
  await page.locator('#event-reason').fill('Venue unavailable for the entire event');
  const accepted = page.waitForResponse(
    (r) => r.url().includes(`/event-cancellations/${event.id}`) && r.request().method() === 'POST',
  );
  await page.getByRole('button', { name: 'Confirm event cancellation', exact: true }).click();
  const response = await accepted;
  expect(response.status()).toBe(202);
  const key = response.request().headers()['idempotency-key'];
  expect(
    (
      await request.post(`/api/v1/event-cancellations/${event.id}`, {
        headers: { ...headers, 'Idempotency-Key': key },
        data: { reason: 'Venue unavailable for the entire event' },
      })
    ).status(),
  ).toBe(202);
  expect((await request.get(`/api/v1/events/${event.id}`)).status()).toBe(404);
  expect((await request.get(`/api/v1/events/${event.id}/seats`)).status()).toBe(404);
  expect(
    (
      await request.post(`/api/v1/events/${event.id}/holds`, {
        headers: { ...buyerHeaders, 'Idempotency-Key': randomUUID() },
        data: { seatId: seats[3].id },
      })
    ).status(),
  ).toBe(409);
  expect(
    (
      await request.post(`/api/v1/orders/${unpaid.orderId}/payment`, {
        headers: { ...buyerHeaders, 'Idempotency-Key': randomUUID() },
      })
    ).status(),
  ).toBe(409);
  expect(
    (
      await request.post('/api/v1/gate/admit', {
        headers: { ...headers, 'Idempotency-Key': randomUUID() },
        data: { eventId: event.id, code },
      })
    ).ok(),
  ).toBe(false);
  expect(
    (
      await request.get(`/api/v1/tickets/${order.orderId}/download`, { headers: buyerHeaders })
    ).status(),
  ).toBe(404);
  let final;
  await expect
    .poll(
      async () => {
        const r = await request.get(`/api/v1/event-cancellations/${event.id}`, { headers });
        expect(r.status()).toBe(200);
        final = await r.json();
        return final.status;
      },
      { timeout: 45000, intervals: [2000] },
    )
    .toBe('Completed');
  expect(final!.totalBookings).toBe(2);
  expect(final!.completedBookings).toBe(2);
  expect(final!.totals).toEqual([
    { currency: 'JOD', paidAmount: 70, refundedAmount: 70, remainingAmount: 0 },
  ]);
  await page.getByRole('button', { name: 'Refresh status', exact: true }).click();
  await expect(page.getByRole('heading', { name: 'Completed', exact: true })).toBeVisible();
  await page.screenshot({ path: info.outputPath('event-cancellation-live.png'), fullPage: true });
  const sql = `IF (SELECT COUNT(*) FROM dbo.EventCancellations WHERE EventId='${event.id}')<>1 THROW 51000,'Duplicate event cancellation',1;
IF (SELECT COUNT(*) FROM dbo.SeatCancellations WHERE OrderId='${order.orderId}')<>2 THROW 51000,'Unexpected refund count',1;
IF (SELECT SUM(RefundAmount) FROM dbo.SeatCancellations WHERE OrderId='${order.orderId}' AND CompletedAt IS NOT NULL)<>70 THROW 51000,'Remaining refund mismatch',1;
IF EXISTS(SELECT 1 FROM dbo.Cancellations WHERE OrderId='${order.orderId}') THROW 51000,'Mixed whole refund',1;
IF EXISTS(SELECT 1 FROM dbo.Seats WHERE EventId='${event.id}' AND (SoldOrderId IS NOT NULL OR ActiveHoldId IS NOT NULL)) THROW 51000,'Inventory not released',1;
IF EXISTS(SELECT 1 FROM dbo.EventCancellationItems WHERE EventId='${event.id}' AND PreparedAt IS NULL) THROW 51000,'Incomplete preparation',1;`;
  await writeFile(info.outputPath('assert-event-cancellation.sql'), sql);
  await writeFile(
    info.outputPath('event-cancellation-proof.json'),
    JSON.stringify(
      {
        eventId: event.id,
        paidOrderId: order.orderId,
        unpaidOrderId: unpaid.orderId,
        status: final!.status,
        totals: final!.totals,
        duplicateRequestAccepted: true,
        closedSales: true,
        closedAdmission: true,
      },
      null,
      2,
    ),
  );
});
