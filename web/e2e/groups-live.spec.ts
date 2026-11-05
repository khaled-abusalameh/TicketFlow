import { test, expect } from '@playwright/test';
import { randomUUID } from 'node:crypto';
import { writeFile } from 'node:fs/promises';
import { approveFixture, createHallEvent } from './venue-fixture';

test('overlapping real groups produce one complete booking, payment and signed group PDF', async ({
  browser,
  request,
  baseURL,
}, info) => {
  test.setTimeout(180000);
  const suffix = randomUUID(),
    password = 'Group verification passphrase 2026!';
  const email = `group-organizer-${suffix}@example.test`;
  const registration = await request.post('/api/v1/auth/register', {
    data: { email, password, displayName: 'Group organizer' },
  });
  expect(registration.status()).toBe(200);
  const registered = await registration.json();
  const organizer = await approveFixture(request, registered.user.id, email, password);
  const headers = { Authorization: `Bearer ${organizer.accessToken}` };
  const created = await createHallEvent(
    request,
    headers,
    'groups-' + suffix,
    'Group booking verification',
    1,
    6,
  );
  expect(created.status()).toBe(200);
  const event = await created.json();
  expect(
    (await request.post(`/api/v1/organizer/events/${event.id}/publish`, { headers })).status(),
  ).toBe(200);
  const contexts = await Promise.all([
    browser.newContext({ baseURL }),
    browser.newContext({ baseURL }),
  ]);
  try {
    const buyers = [];
    for (let i = 0; i < 2; i++) {
      const registeredBuyer = await contexts[i].request.post('/api/v1/auth/register', {
        data: {
          email: `group-buyer-${i}-${suffix}@example.test`,
          password,
          displayName: 'Group buyer',
        },
      });
      expect(registeredBuyer.status()).toBe(200);
      buyers.push(await registeredBuyer.json());
    }
    const pages = await Promise.all(contexts.map((c) => c.newPage()));
    for (let i = 0; i < 2; i++) {
      await pages[i].goto('/events/' + event.id);
      for (const label of i === 0 ? ['A01', 'A02'] : ['A02', 'A03'])
        await pages[i].getByRole('gridcell', { name: new RegExp('^' + label + ',') }).click();
    }
    const responses = pages.map((page) =>
      page.waitForResponse(
        (r) => r.url().endsWith('/group-holds') && r.request().method() === 'POST',
      ),
    );
    await Promise.all(
      pages.map((page) =>
        page.getByRole('button', { name: 'Hold these seats', exact: true }).click(),
      ),
    );
    const holds = await Promise.all(responses);
    expect(holds.map((r) => r.status()).sort()).toEqual([201, 409]);
    const winnerIndex = holds.findIndex((r) => r.status() === 201);
    const winner = pages[winnerIndex];
    await expect(winner).toHaveURL(/checkout/);
    const orderId = new URL(winner.url()).pathname.split('/').pop()!;
    const buyerHeaders = { Authorization: `Bearer ${buyers[winnerIndex].accessToken}` };
    const detail = await (
      await request.get(`/api/v1/orders/${orderId}/details`, { headers: buyerHeaders })
    ).json();
    expect(detail.order.seats).toHaveLength(2);
    expect(detail.order.amount).toBe(70);
    await expect(winner.locator('.booking-lines li')).toHaveCount(2);
    const replay = await request.post(`/api/v1/events/${event.id}/group-holds`, {
      headers: {
        ...buyerHeaders,
        'Idempotency-Key': holds[winnerIndex].request().headers()['idempotency-key'],
      },
      data: { seatIds: detail.order.seats.map((s: { seatId: string }) => s.seatId).reverse() },
    });
    expect(replay.status()).toBe(201);
    expect((await replay.json()).orderId).toBe(orderId);
    const stranger = await request.get(`/api/v1/orders/${orderId}/details`, {
      headers: { Authorization: `Bearer ${buyers[1 - winnerIndex].accessToken}` },
    });
    expect(stranger.status()).toBe(404);
    await winner.getByRole('button', { name: 'Confirm demo payment', exact: true }).click();
    await expect(winner.getByRole('heading', { name: 'YOU’RE ON THE LIST.' })).toBeVisible();
    await winner.getByRole('link', { name: 'Go to my tickets' }).click();
    await expect(winner.locator('.ticket .badge')).toHaveText(['✓ Ready', '✓ Ready'], {
      timeout: 40000,
    });
    await expect(winner.locator('app-qr img')).toHaveCount(2);
    const tickets = await (await request.get('/api/v1/tickets', { headers: buyerHeaders })).json();
    expect(tickets).toHaveLength(1);
    expect(tickets[0].seats).toHaveLength(2);
    const validated = await request.post('/api/v1/organizer/tickets/validate', {
      headers,
      data: { code: tickets[0].seatTickets[0].qrPayload },
    });
    expect(validated.status()).toBe(200);
    expect((await validated.json()).seats).toHaveLength(1);
    const pending = winner.waitForEvent('download');
    await winner.getByRole('button', { name: 'Download ticket PDF', exact: true }).first().click();
    await (await pending).saveAs(info.outputPath('group-ticket.pdf'));
    await writeFile(
      info.outputPath('group-ticket.json'),
      JSON.stringify({
        qr: tickets[0].seatTickets[0].qrPayload,
        seat: tickets[0].seatTickets[0].label,
        amount: '35.000 JOD',
      }),
    );
    const seats = await (await request.get(`/api/v1/events/${event.id}/seats`)).json();
    expect(seats.seats.filter((s: { status: string }) => s.status === 'Sold')).toHaveLength(2);
    expect(seats.seats.filter((s: { status: string }) => s.status === 'Available')).toHaveLength(4);
    const notes = await (
      await request.get('/api/v1/notifications', { headers: buyerHeaders })
    ).json();
    expect(notes).toHaveLength(1);
    await writeFile(
      info.outputPath('group-proof.json'),
      JSON.stringify(
        {
          eventId: event.id,
          orderId,
          seats: tickets[0].seatLabel,
          amount: 70,
          orders: 1,
          tickets: 1,
          notifications: notes.length,
          replaySameOrder: true,
          strangerDenied: true,
        },
        null,
        2,
      ),
    );
    await writeFile(
      info.outputPath('assert-group.sql'),
      `SET NOCOUNT ON;
IF (SELECT COUNT(*) FROM dbo.Orders WHERE EventId='${event.id}') <> 1 THROW 51000, 'Expected one group order', 1;
IF (SELECT COUNT(*) FROM dbo.OrderSeats WHERE OrderId='${orderId}') <> 2 THROW 51000, 'Expected two order seats', 1;
IF (SELECT COUNT(*) FROM dbo.Seats WHERE EventId='${event.id}' AND SoldOrderId='${orderId}') <> 2 THROW 51000, 'Expected two sold seats', 1;
IF (SELECT COUNT(*) FROM dbo.Holds WHERE EventId='${event.id}') <> 2 THROW 51000, 'Partial losing hold', 1;
`,
    );
  } finally {
    await Promise.all(contexts.map((c) => c.close()));
  }
});
