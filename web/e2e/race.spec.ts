import { test, expect } from '@playwright/test';
import { randomUUID } from 'node:crypto';
import { writeFile } from 'node:fs/promises';

// Real HTTP only. The barrier delays requests; it never mocks their responses.
test('two buyers race across APIs and only the winner receives a worker ticket', async ({
  browser,
  request,
  baseURL,
}, info) => {
  test.setTimeout(150000);
  const suffix = randomUUID();
  const password = 'Race verification passphrase 2026!';
  const registration = await request.post('/api/v1/auth/register', {
    data: {
      email: `race-organizer-${suffix}@example.test`,
      password,
      displayName: 'Race Organizer',
      organizer: true,
    },
  });
  expect(registration.status()).toBe(200);
  const owner = await registration.json();
  const organizerHeaders = { Authorization: `Bearer ${owner.accessToken}` };
  const created = await request.post('/api/v1/organizer/events', {
    headers: organizerHeaders,
    data: {
      slug: `race-${suffix}`,
      title: 'ONE SEAT. TWO BUYERS.',
      venue: 'Amman — concurrency demonstration',
      startsAt: new Date(Date.now() + 14 * 86400000).toISOString(),
      seats: Array.from({ length: 500 }, (_, i) => ({
        label: `${String.fromCharCode(65 + Math.floor(i / 20))}${String((i % 20) + 1).padStart(2, '0')}`,
        tier: 'Stalls',
        amount: 35,
        currency: 'JOD',
      })),
    },
  });
  expect(created.status()).toBe(201);
  const event = await created.json();
  expect(
    (
      await request.post(`/api/v1/organizer/events/${event.id}/publish`, {
        headers: organizerHeaders,
      })
    ).status(),
  ).toBe(200);
  const contexts = await Promise.all(
    [0, 1].map(() =>
      browser.newContext({
        baseURL,
        viewport: { width: 900, height: 950 },
        reducedMotion: 'reduce',
      }),
    ),
  );
  const pages = await Promise.all(contexts.map((context) => context.newPage()));
  const frames: { title: string; left: string; right: string }[] = [];
  const backends: string[] = [];
  const auth: { accessToken: string; user: { id: string } }[] = [];
  const snapshots = async (title: string) => {
    const names = [`race-${frames.length}-left.png`, `race-${frames.length}-right.png`];
    await Promise.all(
      pages.map(async (page, i) => {
        await page.evaluate(() => window.scrollTo(0, 0));
        const grid = page.getByRole('grid');
        if (await grid.count()) {
          await grid.evaluate((element) =>
            window.scrollTo(0, window.scrollY + element.getBoundingClientRect().top - 80),
          );
        }
        // Never publish an admission credential in the GIF.
        await page.screenshot({
          path: info.outputPath(names[i]),
          mask: [page.getByAltText('Signed ticket QR for venue verification')],
          maskColor: '#1c2823',
        });
      }),
    );
    frames.push({ title, left: names[0], right: names[1] });
  };
  try {
    if (process.env['TICKETFLOW_COMPOSE']) {
      for (const [index, context] of contexts.entries()) {
        for (let attempt = 0; attempt < 32; attempt++) {
          await context.addCookies([
            { name: 'tf_route', value: `race-${index}-${attempt}`, url: baseURL! },
          ]);
          const backend = (await context.request.get('/health/ready')).headers()[
            'x-ticketflow-upstream'
          ];
          expect(backend).toBeTruthy();
          if (index === 0 || backend !== backends[0]) {
            backends.push(backend);
            break;
          }
        }
      }
      expect(backends).toHaveLength(2);
      expect(backends[0]).not.toBe(backends[1]);
    }
    const soldFrames: string[][] = [[], []];
    for (const [i, page] of pages.entries()) {
      page.on('websocket', (socket) => {
        if (socket.url().includes('/hubs/seats'))
          socket.on('framereceived', ({ payload }) => soldFrames[i].push(payload.toString()));
      });
      const email = `race-${i}-${suffix}@example.test`;
      const registered = await contexts[i].request.post('/api/v1/auth/register', {
        data: { email, password, displayName: 'Buyer ' + (i + 1), organizer: false },
      });
      expect(registered.status()).toBe(200);
      auth.push(await registered.json());
      await page.goto('/login?returnUrl=' + encodeURIComponent('/events/' + event.id));
      await page.getByLabel('Email address').fill(email);
      await page.getByLabel('Password', { exact: true }).fill(password);
      await page.getByRole('button', { name: 'Sign in', exact: true }).click();
      await expect(page.getByRole('gridcell')).toHaveCount(500);
      await expect
        .poll(() => soldFrames[i].some((frame) => frame.includes('Available')))
        .toBeTruthy();
      await page.getByRole('gridcell', { name: /^A01,/ }).click();
    }
    await snapshots('Both buyers select A01 from 500 real seats');
    let arrivals = 0;
    let release!: () => void;
    const barrier = new Promise<void>((resolve) => {
      release = resolve;
    });
    for (const page of pages)
      await page.route('**/api/v1/events/*/holds', async (route) => {
        if (++arrivals === 2) release();
        await barrier;
        await route.continue();
      });
    const results = pages.map((page) =>
      page.waitForResponse((r) => r.url().endsWith('/holds') && r.request().method() === 'POST'),
    );
    await Promise.all(
      pages.map((page) =>
        page.getByRole('button', { name: 'Hold this seat', exact: true }).click(),
      ),
    );
    const responses = await Promise.all(results);
    expect(arrivals).toBe(2);
    expect(responses.map((response) => response.status()).sort()).toEqual([201, 409]);
    if (backends.length) {
      expect(responses.map((response) => response.headers()['x-ticketflow-upstream'])).toEqual(
        backends,
      );
    }
    const winnerIndex = responses.findIndex((response) => response.status() === 201);
    const loserIndex = 1 - winnerIndex;
    const winner = pages[winnerIndex],
      loser = pages[loserIndex];
    const receipt = await responses[winnerIndex].json();
    const winnerHeaders = { Authorization: `Bearer ${auth[winnerIndex].accessToken}` };
    const loserHeaders = { Authorization: `Bearer ${auth[loserIndex].accessToken}` };
    await expect(winner).toHaveURL(/\/checkout\//);
    await expect(loser.getByRole('alert')).toBeVisible();
    await snapshots('Released together: one HTTP 201, one HTTP 409');
    await winner.getByRole('button', { name: 'Confirm demo payment', exact: true }).click();
    await expect(winner.getByRole('heading', { name: 'YOU’RE ON THE LIST.' })).toBeVisible();
    await expect
      .poll(
        () =>
          soldFrames[loserIndex].some(
            (frame) => frame.includes('SeatChanged') && frame.includes('Sold'),
          ),
        { timeout: 30000 },
      )
      .toBeTruthy();
    await expect(loser.getByRole('gridcell', { name: /^A01,/ })).toHaveAttribute(
      'aria-disabled',
      'true',
    );
    await snapshots('Winner pays; the other browser receives Sold live');
    await Promise.all(pages.map((page) => page.goto('/tickets')));
    await expect(winner.locator('.ticket .badge')).toHaveText('✓ Ready', { timeout: 30000 });
    await expect(winner.locator('.ticket-item')).toHaveCount(1);
    await expect(winner.locator('.seat-number')).toHaveText('A01');
    await expect(winner.getByAltText('Signed ticket QR for venue verification')).toBeVisible();
    await expect(loser.getByRole('heading', { name: 'Your first stub is waiting.' })).toBeVisible();
    const tickets = await (
      await winner.request.get('/api/v1/tickets', { headers: winnerHeaders })
    ).json();
    expect(tickets).toHaveLength(1);
    expect(tickets[0].orderId).toBe(receipt.orderId);
    expect(
      await (await loser.request.get('/api/v1/tickets', { headers: loserHeaders })).json(),
    ).toEqual([]);
    expect(
      (
        await loser.request.get(`/api/v1/tickets/${receipt.orderId}/download`, {
          headers: loserHeaders,
        })
      ).status(),
    ).toBe(404);
    expect(
      (
        await loser.request.get(`/api/v1/orders/${receipt.orderId}`, { headers: loserHeaders })
      ).status(),
    ).toBe(404);
    const validated = await request.post('/api/v1/organizer/tickets/validate', {
      headers: organizerHeaders,
      data: { code: tickets[0].qrPayload },
    });
    expect(validated.status()).toBe(200);
    const pdf = await winner.request.get(`/api/v1/tickets/${receipt.orderId}/download`, {
      headers: winnerHeaders,
    });
    expect(pdf.status()).toBe(200);
    await writeFile(info.outputPath('ticket.pdf'), await pdf.body());
    await writeFile(
      info.outputPath('ticket.json'),
      JSON.stringify({ qr: tickets[0].qrPayload, seat: 'A01', amount: '35.000 JOD' }),
    );
    await snapshots('Worker-ready ticket for the winner; no ticket for the loser (QR masked)');
    for (const id of [event.id, receipt.orderId, auth[winnerIndex].user.id])
      expect(id).toMatch(/^[0-9a-f-]{36}$/i);
    await writeFile(
      info.outputPath('assert-race.sql'),
      `SET NOCOUNT ON;
DECLARE @event uniqueidentifier='${event.id}', @order uniqueidentifier='${receipt.orderId}', @customer uniqueidentifier='${auth[winnerIndex].user.id}';
IF (SELECT COUNT(*) FROM dbo.Orders WHERE EventId=@event) <> 1 THROW 51000, 'Race created more than one order', 1;
IF (SELECT COUNT(*) FROM dbo.Orders WHERE EventId=@event AND Id=@order AND CustomerId=@customer AND Status=1) <> 1 THROW 51000, 'Wrong paid winner', 1;
IF (SELECT COUNT(*) FROM dbo.Seats WHERE EventId=@event AND SoldOrderId IS NOT NULL) <> 1 THROW 51000, 'Wrong sold seat count', 1;
IF NOT EXISTS (SELECT 1 FROM dbo.Seats WHERE EventId=@event AND Label='A01' AND SoldOrderId=@order) THROW 51000, 'A01 is not owned by winner', 1;
IF (SELECT COUNT(*) FROM dbo.Tickets WHERE OrderId=@order AND CustomerId=@customer) <> 1 THROW 51000, 'Missing worker ticket', 1;
PRINT 'PASS: one order, one paid winner, one sold A01, one owner-scoped worker ticket';
`,
    );
    const proof = {
      eventId: event.id,
      orderId: receipt.orderId,
      winner: winnerIndex + 1,
      statuses: responses.map((response) => response.status()),
      backends,
      workerReady: true,
      loserHasNoTicket: true,
      crossOwnerDenied: true,
      realtimeSold: true,
      frames,
    };
    await writeFile(info.outputPath('race-proof.json'), JSON.stringify(proof, null, 2));
    console.log(
      JSON.stringify({
        winner: proof.winner,
        statuses: proof.statuses,
        backends,
        workerReady: true,
        crossOwnerDenied: true,
      }),
    );
  } finally {
    await Promise.all(contexts.map((context) => context.close()));
  }
});
