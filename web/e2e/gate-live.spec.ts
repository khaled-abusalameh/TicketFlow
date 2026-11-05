import { test, expect } from '@playwright/test';
import { randomUUID } from 'node:crypto';
import { writeFile } from 'node:fs/promises';
import { approveFixture } from './venue-fixture';

test('independent seat QRs allow separate arrivals and reject concurrent reuse', async ({
  browser,
  request,
  baseURL,
}, info) => {
  test.setTimeout(180000);
  const suffix = randomUUID(),
    password = 'Gate fixture passphrase 2026!';
  const email = `gate-admin-${suffix}@example.test`;
  const registered = await request.post('/api/v1/auth/register', {
    data: { email, password, displayName: 'Gate admin' },
  });
  expect(registered.status()).toBe(200);
  const admin = await approveFixture(request, (await registered.json()).user.id, email, password);
  const headers = { Authorization: `Bearer ${admin.accessToken}` };
  const venueResponse = await request.post('/api/v1/management/venues', {
    headers,
    data: { name: 'Gate venue ' + suffix, address: 'Amman' },
  });
  expect(venueResponse.status()).toBe(200);
  const venue = await venueResponse.json();
  const hallResponse = await request.post(`/api/v1/management/venues/${venue.id}/halls`, {
    headers,
    data: { name: 'Entry hall', rows: 1, columns: 2, tier: 'Stalls', revision: 0 },
  });
  expect(hallResponse.status()).toBe(200);
  const hall = await hallResponse.json();
  const created = await request.post('/api/v1/management/events', {
    headers,
    data: {
      hallId: hall.id,
      hallRevision: hall.revision,
      slug: 'gate-' + suffix,
      title: 'Live gate group',
      startsAt: new Date(Date.now() + 864000000).toISOString(),
      endsAt: new Date(Date.now() + 871200000).toISOString(),
      amount: 35,
      currency: 'JOD',
    },
  });
  expect(created.status()).toBe(200);
  const event = await created.json();
  expect(
    (await request.post(`/api/v1/organizer/events/${event.id}/publish`, { headers })).status(),
  ).toBe(200);
  const contexts = await Promise.all([
    browser.newContext({ baseURL }),
    browser.newContext({ baseURL }),
    browser.newContext({ baseURL }),
  ]);
  try {
    const inspectors = [];
    for (let i = 0; i < 2; i++) {
      const email = `gate-staff-${i}-${suffix}@example.test`;
      const reg = await contexts[i].request.post('/api/v1/auth/register', {
        data: { email, password, displayName: `Inspector ${i + 1}` },
      });
      expect(reg.status()).toBe(200);
      const account = await reg.json();
      expect(account.user.role).toBe('Customer');
      expect(
        (
          await request.put('/api/v1/management/permissions', {
            headers,
            data: { email, permission: 'Inspector' },
          })
        ).status(),
      ).toBe(200);
      expect(
        (
          await request.put(`/api/v1/management/venues/${venue.id}/members`, {
            headers,
            data: { email, permission: 'Inspector' },
          })
        ).status(),
      ).toBe(200);
      const login = await contexts[i].request.post('/api/v1/auth/login', {
        data: { email, password },
      });
      expect(login.status()).toBe(200);
      inspectors.push(await login.json());
    }
    const buyerReg = await contexts[2].request.post('/api/v1/auth/register', {
      data: { email: `gate-buyer-${suffix}@example.test`, password, displayName: 'Gate buyer' },
    });
    expect(buyerReg.status()).toBe(200);
    const buyer = await buyerReg.json();
    const buyerHeaders = { Authorization: `Bearer ${buyer.accessToken}` };
    const inventory = await (await request.get(`/api/v1/events/${event.id}/seats`)).json();
    const held = await request.post(`/api/v1/events/${event.id}/group-holds`, {
      headers: { ...buyerHeaders, 'Idempotency-Key': randomUUID() },
      data: { seatIds: inventory.seats.map((s: { id: string }) => s.id) },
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
          code = tickets[0]?.seatTickets?.[0]?.qrPayload || '';
          return Boolean(code);
        },
        { timeout: 40000 },
      )
      .toBeTruthy();
    const issued = (
      await (await request.get('/api/v1/tickets', { headers: buyerHeaders })).json()
    )[0];
    expect(issued.qrPayload).toBeNull();
    expect(issued.seatTickets).toHaveLength(2);
    expect(new Set(issued.seatTickets.map((t: { qrPayload: string }) => t.qrPayload)).size).toBe(2);
    for (const ticket of issued.seatTickets) {
      const path = `/api/v1/tickets/${order.orderId}/seats/${ticket.seatId}/download`;
      const pdf = await request.get(path, { headers: buyerHeaders });
      expect(pdf.status()).toBe(200);
      await writeFile(info.outputPath('seat-' + ticket.label + '.pdf'), await pdf.body());
      await writeFile(
        info.outputPath('seat-' + ticket.label + '.json'),
        JSON.stringify({ qr: ticket.qrPayload, seat: ticket.label, amount: '35.000 JOD' }),
      );
      expect((await request.get(path, { headers })).status()).toBe(404);
    }
    expect(
      (
        await request.get(`/api/v1/tickets/${order.orderId}/seats/${randomUUID()}/download`, {
          headers: buyerHeaders,
        })
      ).status(),
    ).toBe(404);
    const bundle = await request.get(`/api/v1/tickets/${order.orderId}/download`, {
      headers: buyerHeaders,
    });
    expect(bundle.status()).toBe(200);
    await writeFile(info.outputPath('all-seats.pdf'), await bundle.body());
    await writeFile(
      info.outputPath('all-seats.json'),
      JSON.stringify({
        pages: issued.seatTickets.map((t: { qrPayload: string; label: string }) => ({
          qr: t.qrPayload,
          seat: t.label,
          amount: '35.000 JOD',
        })),
      }),
    );
    const pages = await Promise.all(contexts.slice(0, 2).map((c) => c.newPage()));
    for (const page of pages) {
      await page.goto('/gate');
      await page.getByRole('combobox').selectOption(event.id);
      await page.getByRole('textbox').fill(code);
      await page.getByRole('button', { name: 'Inspect ticket', exact: true }).click();
      await expect(page.getByRole('heading', { name: 'Ready to confirm' })).toBeVisible();
      await expect(page.locator('.seat-list')).toContainText('A01');
    }
    const responses = pages.map((p) =>
      p.waitForResponse((r) => r.url().endsWith('/gate/admit') && r.request().method() === 'POST'),
    );
    await Promise.all(
      pages.map((p) => p.getByRole('button', { name: 'Confirm seat entry' }).click()),
    );
    const admissions = await Promise.all(responses);
    expect(admissions.every((r) => r.status() === 200)).toBeTruthy();
    await expect
      .poll(async () =>
        (
          await Promise.all(
            pages.map((p) =>
              p.getByRole('heading', { name: 'ENTRY RECORDED', exact: true }).count(),
            ),
          )
        ).reduce((a, b) => a + b, 0),
      )
      .toBe(1);
    const winnerIndex = (await pages[0]
      .getByRole('heading', { name: 'ENTRY RECORDED', exact: true })
      .count())
      ? 0
      : 1;
    await expect(
      pages[1 - winnerIndex].getByRole('heading', { name: 'ALREADY USED — ENTRY REFUSED' }),
    ).toBeVisible();
    const staffHeaders = { Authorization: `Bearer ${inspectors[winnerIndex].accessToken}` };
    const replay = await request.post('/api/v1/gate/admit', {
      headers: {
        ...staffHeaders,
        'Idempotency-Key': admissions[winnerIndex].request().headers()['idempotency-key'],
      },
      data: { eventId: event.id, code },
    });
    expect(replay.status()).toBe(200);
    expect((await replay.json()).status).toBe('Replay');
    const reused = await request.post('/api/v1/gate/admit', {
      headers: { ...staffHeaders, 'Idempotency-Key': randomUUID() },
      data: { eventId: event.id, code },
    });
    expect((await reused.json()).status).toBe('AlreadyUsed');
    const history = await (
      await request.get(`/api/v1/gate/events/${event.id}/admissions`, { headers: staffHeaders })
    ).json();
    expect(history).toHaveLength(1);
    expect(history[0].seats).toHaveLength(1);
    expect(
      (await request.get('/api/v1/management/users', { headers: staffHeaders })).status(),
    ).toBe(403);
    expect(
      (await request.get('/api/v1/organizer/dashboard', { headers: staffHeaders })).status(),
    ).toBe(403);
    const partial = (
      await (await request.get('/api/v1/tickets', { headers: buyerHeaders })).json()
    )[0];
    expect(
      partial.seatTickets.filter((t: { admittedAt: string | null }) => t.admittedAt),
    ).toHaveLength(1);
    expect(
      (
        await request.post(`/api/v1/bookings/${order.orderId}/cancel`, {
          headers: { ...buyerHeaders, 'Idempotency-Key': randomUUID() },
          data: { reason: 'One person already entered' },
        })
      ).status(),
    ).toBe(409);
    const secondCode = issued.seatTickets[1].qrPayload;
    const conflict = await request.post('/api/v1/gate/admit', {
      headers: {
        ...staffHeaders,
        'Idempotency-Key': admissions[winnerIndex].request().headers()['idempotency-key'],
      },
      data: { eventId: event.id, code: secondCode },
    });
    expect(conflict.status()).toBe(409);
    const secondPage = pages[1 - winnerIndex];
    await secondPage.getByRole('button', { name: 'Next ticket' }).click();
    await secondPage.getByRole('textbox').fill(secondCode);
    await secondPage.getByRole('button', { name: 'Inspect ticket', exact: true }).click();
    await expect(secondPage.getByRole('heading', { name: 'Ready to confirm' })).toBeVisible();
    await expect(secondPage.locator('.seat-list')).toContainText('A02');
    await secondPage.getByRole('button', { name: 'Confirm seat entry' }).click();
    await expect(
      secondPage.getByRole('heading', { name: 'ENTRY RECORDED', exact: true }),
    ).toBeVisible();
    const finalHistory = await (
      await request.get(`/api/v1/gate/events/${event.id}/admissions`, { headers: staffHeaders })
    ).json();
    expect(finalHistory).toHaveLength(2);
    expect(new Set(finalHistory.map((h: { seatId: string }) => h.seatId)).size).toBe(2);
    expect(Date.parse(finalHistory[0].admittedAt)).toBeGreaterThan(
      Date.parse(finalHistory[1].admittedAt),
    );
    const finalTickets = (
      await (await request.get('/api/v1/tickets', { headers: buyerHeaders })).json()
    )[0];
    expect(
      finalTickets.seatTickets.every((t: { admittedAt: string | null }) => t.admittedAt),
    ).toBeTruthy();
    await pages[winnerIndex]
      .locator('.result-panel')
      .screenshot({ path: info.outputPath('admitted-group.png') });
    expect(
      (
        await request.delete(
          `/api/v1/management/venues/${venue.id}/members/${inspectors[winnerIndex].user.id}`,
          { headers },
        )
      ).status(),
    ).toBe(200);
    expect(
      (
        await request.post('/api/v1/gate/admit', {
          headers: { ...staffHeaders, 'Idempotency-Key': randomUUID() },
          data: { eventId: event.id, code },
        })
      ).status(),
    ).toBe(403);
    await writeFile(
      info.outputPath('gate-proof.json'),
      JSON.stringify(
        {
          eventId: event.id,
          orderId: order.orderId,
          admissionRows: finalHistory.length,
          independentSeats: finalHistory.map((h: { seats: string[] }) => h.seats[0]),
          separateArrivalTimes: true,
          partialEntryBlocksWholeCancellation: true,
          crossSeatRequestKeyRejected: true,
          ownerOnlySeatPdf: true,
          seats: history[0].seats,
          concurrentWinner: 1,
          reused: 'AlreadyUsed',
          retry: 'Replay',
          revokedTokenDenied: true,
          adminAndFinanceDenied: true,
        },
        null,
        2,
      ),
    );
    await writeFile(
      info.outputPath('assert-admission.sql'),
      `IF (SELECT COUNT(*) FROM dbo.SeatAdmissions WHERE OrderId='${order.orderId}') <> 2 THROW 51000, 'Expected one admission per seat', 1;`,
    );
  } finally {
    await Promise.all(contexts.map((c) => c.close()));
  }
});
