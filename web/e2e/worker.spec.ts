import { test, expect } from '@playwright/test';
import { randomUUID } from 'node:crypto';
import { readFile, writeFile } from 'node:fs/promises';

// Opt-in, real local services. Creates isolated demo accounts/event; never mocks HTTP.
// API, worker, SQL, RabbitMQ and Redis must already be running.
test('paid booking reaches worker projections, signed QR, realtime and revenue CSV', async ({
  browser,
  request,
  baseURL,
}, testInfo) => {
  test.setTimeout(150000);
  const suffix = randomUUID();
  const email = `organizer-${suffix}@example.test`;
  const password = 'Local worker verification passphrase 2026!';
  const registration = await request.post('/api/v1/auth/register', {
    data: { email, password, displayName: 'Local Demo Organizer', organizer: true },
  });
  expect(registration.ok()).toBeTruthy();
  const organizerAuth = await registration.json();
  const headers = { Authorization: `Bearer ${organizerAuth.accessToken}` };
  const created = await request.post('/api/v1/organizer/events', {
    headers,
    data: {
      slug: `worker-demo-${suffix}`,
      title: 'Worker Verification — Demo',
      venue: 'Local test venue',
      startsAt: new Date(Date.now() + 14 * 86400000).toISOString(),
      seats: ['A01', 'A02'].map((label) => ({
        label,
        tier: 'Stalls',
        amount: 35,
        currency: 'JOD',
      })),
    },
  });
  expect(created.status()).toBe(201);
  const event = await created.json();
  expect(
    (await request.post(`/api/v1/organizer/events/${event.id}/publish`, { headers })).ok(),
  ).toBeTruthy();
  const buyerContext = await browser.newContext({ baseURL });
  const organizerContext = await browser.newContext({ baseURL });
  try {
    if (process.env['TICKETFLOW_COMPOSE']) {
      await organizerContext.addCookies([{ name: 'tf_route', value: 'organizer', url: baseURL! }]);
      const first = (await organizerContext.request.get('/health/ready')).headers()[
        'x-ticketflow-upstream'
      ];
      expect(first).toBeTruthy();
      let second = first;
      for (let i = 0; i < 32 && second === first; i++) {
        await buyerContext.addCookies([{ name: 'tf_route', value: 'buyer-' + i, url: baseURL! }]);
        second = (await buyerContext.request.get('/health/ready')).headers()[
          'x-ticketflow-upstream'
        ];
      }
      expect(second).toBeTruthy();
      expect(second).not.toBe(first);
      console.log(JSON.stringify({ organizerApi: first, buyerApi: second }));
    }
    const buyer = await buyerContext.newPage();
    const organizer = await organizerContext.newPage();
    const frames: string[] = [];
    organizer.on('websocket', (socket) => {
      if (socket.url().includes('/hubs/seats'))
        socket.on('framereceived', ({ payload }) => frames.push(payload.toString()));
    });
    await organizer.goto('/login?returnUrl=' + encodeURIComponent('/events/' + event.id));
    await organizer.getByLabel('Email address').fill(email);
    await organizer.getByLabel('Password', { exact: true }).fill(password);
    await organizer.getByRole('button', { name: 'Sign in', exact: true }).click();
    await expect(organizer.getByRole('gridcell')).toHaveCount(2);
    await expect.poll(() => frames.some((frame) => frame.includes('Available'))).toBeTruthy();

    await buyer.goto('/register?returnUrl=' + encodeURIComponent('/events/' + event.id));
    await buyer.getByLabel('Your name').fill('Local Demo Buyer');
    await buyer.getByLabel('Email address').fill(`buyer-${suffix}@example.test`);
    await buyer.getByLabel('Password', { exact: true }).fill(password);
    await buyer.getByRole('button', { name: 'Create account', exact: true }).click();
    await buyer.getByRole('gridcell', { name: /^A01,/ }).click();
    const holdRequest = buyer.waitForRequest(
      (r) => r.url().endsWith('/holds') && r.method() === 'POST',
    );
    await buyer.getByRole('button', { name: 'Hold this seat', exact: true }).click();
    const buyerHeaders = { Authorization: (await holdRequest).headers()['authorization'] };
    await expect(buyer).toHaveURL(/\/checkout\//);
    await buyer.getByRole('button', { name: 'Confirm demo payment', exact: true }).click();
    await expect(buyer.getByRole('heading', { name: 'YOU’RE ON THE LIST.' })).toBeVisible();
    await expect
      .poll(() => frames.some((frame) => frame.includes('SeatChanged') && frame.includes('Sold')), {
        timeout: 30000,
      })
      .toBeTruthy();
    await expect(organizer.getByRole('gridcell', { name: /^A01,/ })).toHaveAttribute(
      'aria-disabled',
      'true',
    );
    await buyer.goto('/tickets');
    await expect(buyer.locator('.ticket .badge')).toHaveText('✓ Ready', { timeout: 30000 });
    await expect(buyer.getByAltText('Signed ticket QR for venue verification')).toBeVisible();
    await expect(buyer.locator('.updates .update')).toHaveCount(1);
    const tickets = await (
      await buyer.request.get('/api/v1/tickets', { headers: buyerHeaders })
    ).json();
    expect(tickets).toHaveLength(1);
    expect(tickets[0].qrPayload).toMatch(/^TF1\./);
    const notes = await (
      await buyer.request.get('/api/v1/notifications', { headers: buyerHeaders })
    ).json();
    expect(notes).toHaveLength(1);
    expect(notes[0].orderId).toBe(tickets[0].orderId);
    const receiptPending = buyer.waitForEvent('download', { timeout: 20000 });
    await buyer.getByRole('button', { name: 'Download ticket PDF', exact: true }).click();
    const receipt = await receiptPending;
    expect((await readFile((await receipt.path())!)).subarray(0, 5).toString()).toBe('%PDF-');
    await receipt.saveAs(testInfo.outputPath('ticket.pdf'));
    await writeFile(
      testInfo.outputPath('ticket.json'),
      JSON.stringify({ qr: tickets[0].qrPayload, seat: 'A01', amount: '35.000 JOD' }),
    );
    await buyer.screenshot({ path: testInfo.outputPath('ready-ticket.png'), fullPage: true });

    await organizer.goto('/organizer');
    await organizer.locator('.verify-ticket summary').click();
    await organizer.getByLabel('Scan or paste the ticket code').fill(tickets[0].qrPayload);
    await organizer.getByRole('button', { name: 'Verify ticket', exact: true }).click();
    await expect(
      organizer.getByText('Valid paid ticket. Verification does not mark admission.', {
        exact: false,
      }),
    ).toBeVisible();
    await organizer.getByRole('button', { name: 'Export revenue', exact: true }).click();
    await expect(organizer.getByText('Your revenue export is ready.', { exact: true })).toBeVisible(
      { timeout: 30000 },
    );
    const csvPending = organizer.waitForEvent('download');
    await organizer.getByRole('button', { name: 'Download CSV', exact: true }).click();
    const csv = await readFile((await (await csvPending).path())!, 'utf8');
    expect(csv).toContain('Week,EventId,Title,Currency,GrossRevenue,RankWithinWeek,RunningGross');
    expect(csv).toContain(event.id);
    expect(csv).toMatch(/,JOD,35\.0+,1,35\.0+/);
    expect(csv.trim().split(/\r?\n/)).toHaveLength(2);
    await organizer.screenshot({ path: testInfo.outputPath('ready-report.png'), fullPage: true });
    console.log(
      JSON.stringify({
        eventId: event.id,
        orderId: tickets[0].orderId,
        ready: true,
        notifications: notes.length,
        realtimeSold: true,
        revenue: '35.00 JOD',
      }),
    );
  } finally {
    await buyerContext.close();
    await organizerContext.close();
  }
});
