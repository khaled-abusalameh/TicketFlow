import { test, expect } from '@playwright/test';
import { randomUUID } from 'node:crypto';
import { writeFile } from 'node:fs/promises';
import { approveFixture, createHallEvent } from './venue-fixture';

test('real group refund frees inventory, invalidates QR, and admission prevents cancellation', async ({
  browser,
  request,
  baseURL,
}, info) => {
  test.setTimeout(180000);
  const suffix = randomUUID(),
    password = 'Cancellation fixture passphrase 2026!';
  const email = `cancel-admin-${suffix}@example.test`;
  const registered = await request.post('/api/v1/auth/register', {
    data: { email, password, displayName: 'Cancellation admin' },
  });
  expect(registered.status()).toBe(200);
  const admin = await approveFixture(request, (await registered.json()).user.id, email, password);
  const headers = { Authorization: `Bearer ${admin.accessToken}` };
  const created = await createHallEvent(
    request,
    headers,
    'cancel-' + suffix,
    'Live cancellation group',
    1,
    4,
  );
  expect(created.status()).toBe(200);
  const event = await created.json();
  expect(
    (await request.post(`/api/v1/organizer/events/${event.id}/publish`, { headers })).status(),
  ).toBe(200);
  const buyerContext = await browser.newContext({ baseURL });
  try {
    const reg = await buyerContext.request.post('/api/v1/auth/register', {
      data: {
        email: `cancel-buyer-${suffix}@example.test`,
        password,
        displayName: 'Cancellation buyer',
      },
    });
    expect(reg.status()).toBe(200);
    const buyer = await reg.json();
    const buyerHeaders = { Authorization: `Bearer ${buyer.accessToken}` };
    const outsider = await request.post('/api/v1/auth/register', {
      data: {
        email: `cancel-other-${suffix}@example.test`,
        password,
        displayName: 'Unassigned customer',
      },
    });
    expect(outsider.status()).toBe(200);
    const otherHeaders = { Authorization: `Bearer ${(await outsider.json()).accessToken}` };
    const inventory = await (await request.get(`/api/v1/events/${event.id}/seats`)).json();
    const seats = inventory.seats.sort((a: { label: string }, b: { label: string }) =>
      a.label.localeCompare(b.label),
    );
    async function pay(seatIds: string[]) {
      const held = await request.post(`/api/v1/events/${event.id}/group-holds`, {
        headers: { ...buyerHeaders, 'Idempotency-Key': randomUUID() },
        data: { seatIds },
      });
      expect(held.status()).toBe(201);
      const order = await held.json();
      const key = randomUUID();
      await expect
        .poll(
          async () =>
            (
              await request.post(`/api/v1/orders/${order.orderId}/payment`, {
                headers: { ...buyerHeaders, 'Idempotency-Key': key },
              })
            ).status(),
          { timeout: 20000 },
        )
        .toBe(200);
      let code = '';
      await expect
        .poll(
          async () => {
            const tickets = await (
              await request.get('/api/v1/tickets', { headers: buyerHeaders })
            ).json();
            code =
              tickets.find((t: { orderId: string }) => t.orderId === order.orderId)
                ?.seatTickets?.[0]?.qrPayload || '';
            return Boolean(code);
          },
          { timeout: 40000 },
        )
        .toBeTruthy();
      return { ...order, code };
    }
    const ids = seats.slice(0, 2).map((s: { id: string }) => s.id);
    const first = await pay(ids);
    expect(
      (
        await request.post(`/api/v1/bookings/${first.orderId}/cancel`, {
          headers: { ...otherHeaders, 'Idempotency-Key': randomUUID() },
          data: { reason: 'Not my booking' },
        })
      ).status(),
    ).toBe(404);
    const page = await buyerContext.newPage();
    await page.goto('/bookings/' + first.orderId);
    await expect(page.locator('.booking-detail')).toContainText('A01');
    await expect(page.locator('.booking-detail')).toContainText('A02');
    await page.locator('#cancel-reason').fill('Group plans changed');
    await page.getByRole('button', { name: 'Review cancellation' }).click();
    const response = page.waitForResponse(
      (r) =>
        r.url().endsWith(`/bookings/${first.orderId}/cancel`) && r.request().method() === 'POST',
    );
    await page.getByRole('button', { name: 'Confirm cancellation', exact: true }).click();
    const cancelled = await response;
    expect(cancelled.status()).toBe(200);
    // Re-read durable state rather than retaining a browser response body across a dev-server reload.
    const result = await (
      await request.get(`/api/v1/bookings/${first.orderId}`, { headers: buyerHeaders })
    ).json();
    expect(result.cancellation.status).toBe('Refunded');
    expect(result.cancellation.refundAmount).toBe(70);
    await expect(page.locator('.booking-detail')).toContainText('Simulated refund confirmed');
    await page
      .locator('.booking-detail')
      .screenshot({ path: info.outputPath('refund-confirmed.png') });
    expect(
      (
        await request.post('/api/v1/gate/admit', {
          headers: { ...headers, 'Idempotency-Key': randomUUID() },
          data: { eventId: event.id, code: first.code },
        })
      ).status(),
    ).toBe(404);
    expect(
      (
        await request.get(`/api/v1/tickets/${first.orderId}/download`, { headers: buyerHeaders })
      ).status(),
    ).toBe(404);
    const replay = await request.post(`/api/v1/bookings/${first.orderId}/cancel`, {
      headers: {
        ...buyerHeaders,
        'Idempotency-Key': cancelled.request().headers()['idempotency-key'],
      },
      data: { reason: 'Group plans changed' },
    });
    expect(replay.status()).toBe(200);
    expect((await replay.json()).cancellation.refundReference).toBe(
      result.cancellation.refundReference,
    );
    await expect
      .poll(
        async () => {
          const map = await (await request.get(`/api/v1/events/${event.id}/seats`)).json();
          return map.seats.filter(
            (s: { id: string; status: string }) => ids.includes(s.id) && s.status === 'Available',
          ).length;
        },
        { timeout: 30000 },
      )
      .toBe(2);
    const second = await pay(ids);
    expect(
      (
        await request.post('/api/v1/gate/admit', {
          headers: { ...headers, 'Idempotency-Key': randomUUID() },
          data: { eventId: event.id, code: second.code },
        })
      ).status(),
    ).toBe(200);
    for (const actorHeaders of [buyerHeaders, headers]) {
      const denied = await request.post(`/api/v1/bookings/${second.orderId}/cancel`, {
        headers: { ...actorHeaders, 'Idempotency-Key': randomUUID() },
        data: { reason: 'Already admitted' },
      });
      expect(denied.status()).toBe(409);
      expect((await denied.json()).type).toContain('cancellation.admitted');
    }
    await page.goto('/bookings/' + second.orderId);
    await expect(page.locator('.booking-detail')).toContainText('Entry was recorded');
    await expect(page.locator('#cancel-reason')).toHaveCount(0);
    const third = await pay(seats.slice(2, 4).map((s: { id: string }) => s.id));
    const [raceCancel, raceAdmit] = await Promise.all([
      request.post(`/api/v1/bookings/${third.orderId}/cancel`, {
        headers: { ...buyerHeaders, 'Idempotency-Key': randomUUID() },
        data: { reason: 'Concurrent cancellation' },
      }),
      request.post('/api/v1/gate/admit', {
        headers: { ...headers, 'Idempotency-Key': randomUUID() },
        data: { eventId: event.id, code: third.code },
      }),
    ]);
    expect(
      [raceCancel.status(), raceAdmit.status()].filter((status) => status === 200),
    ).toHaveLength(1);
    const winner = raceCancel.status() === 200 ? 'Cancellation' : 'Admission';
    const proof = {
      eventId: event.id,
      refundedOrderId: first.orderId,
      admittedOrderId: second.orderId,
      raceOrderId: third.orderId,
      raceWinner: winner,
      refundAmount: result.cancellation.refundAmount,
      refundReference: result.cancellation.refundReference,
      duplicateRefundReference: 'unchanged',
      releasedSeatsRebooked: 2,
      oldQrStatus: 404,
      oldPdfStatus: 404,
      ownerAndAdminAdmittedCancellationStatus: 409,
      unrelatedCustomerStatus: 404,
    };
    await writeFile(info.outputPath('cancellation-proof.json'), JSON.stringify(proof, null, 2));
    await writeFile(
      info.outputPath('assert-cancellations.sql'),
      `
IF (SELECT COUNT(*) FROM dbo.Cancellations WHERE OrderId='${first.orderId}' AND RefundAmount=70 AND CompletedAt IS NOT NULL AND RefundReference IS NOT NULL)<>1 THROW 51210, 'One completed full refund required', 1;
IF (SELECT Status FROM dbo.Orders WHERE Id='${first.orderId}')<>2 THROW 51211, 'Refunded order not cancelled', 1;
IF EXISTS(SELECT 1 FROM dbo.SeatAdmissions WHERE OrderId='${first.orderId}') THROW 51212, 'Refunded order admitted', 1;
IF (SELECT COUNT(*) FROM dbo.Seats WHERE SoldOrderId='${second.orderId}')<>2 THROW 51213, 'Released seats were not rebooked', 1;
IF (SELECT COUNT(*) FROM dbo.SeatAdmissions WHERE OrderId='${second.orderId}')<>1 THROW 51214, 'Admission missing', 1;
IF EXISTS(SELECT 1 FROM dbo.Cancellations WHERE OrderId='${second.orderId}') THROW 51215, 'Admitted order cancelled', 1;
IF EXISTS(SELECT 1 FROM dbo.Cancellations c JOIN dbo.SeatAdmissions a ON a.OrderId=c.OrderId WHERE c.OrderId='${third.orderId}') THROW 51216, 'Race permitted both actions', 1;
PRINT 'cancellation ledger, seat reuse and admission exclusion verified';
`,
    );
  } finally {
    await buyerContext.close();
  }
});
