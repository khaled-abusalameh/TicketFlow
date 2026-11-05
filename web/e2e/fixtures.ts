import { BrowserContext, Route } from '@playwright/test';
import { randomUUID } from 'node:crypto';
import type {
  BookingReceipt,
  EventDetails,
  OrderDetails,
  Seat,
  TicketView,
} from '../src/app/core/contracts';
export const EVENT_ID = '11111111-1111-4111-8111-111111111111';
export const ORDER_ID = '44444444-4444-4444-8444-444444444444';
export const USER_ID = 'aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa';
export const events: EventDetails[] = [
  {
    id: EVENT_ID,
    slug: 'amman-after-hours',
    title: 'Amman After Hours',
    venue: 'The Courtyard, Abdali',
    startsAt: new Date(Date.now() + 20 * 86400000).toISOString(),
  },
  {
    id: '22222222-2222-4222-8222-222222222222',
    slug: 'salt-sessions',
    title: 'Salt Sessions',
    venue: 'The Old House, Salt',
    startsAt: new Date(Date.now() + 28 * 86400000).toISOString(),
  },
  {
    id: '33333333-3333-4333-8333-333333333333',
    slug: 'red-sand-live',
    title: 'Red Sand Live',
    venue: 'Wadi Rum Camp Stage',
    startsAt: new Date(Date.now() + 40 * 86400000).toISOString(),
  },
];
export interface FixtureOptions {
  userId?: string;
  role?: 'Customer' | 'Organizer';
  signedIn?: boolean;
  emptyEvents?: boolean;
  emptyTickets?: boolean;
  failEvents?: boolean;
  expired?: boolean;
  preparing?: boolean;
  paymentFailure?: boolean;
}
export class FixtureState {
  readonly seats = new Map<string, Seat[]>();
  readonly orders = new Map<string, { detail: OrderDetails; owner: string }>();
  readonly keys = new Map<string, BookingReceipt>();
  readonly calls: { path: string; method: string; key: string | undefined }[] = [];
  readonly drafts: EventDetails[] = [];
  paid = 0;
  holds = 0;
  reportChecks = 0;
  constructor() {
    events.forEach((event, index) =>
      this.seats.set(
        event.id,
        Array.from({ length: 500 }, (_, i) => {
          const row = Math.floor(i / 20),
            column = i % 20;
          const status =
            row < 5 && column % 4 !== 0 ? 'Sold' : i % 23 === 0 && i !== 0 ? 'Held' : 'Available';
          return {
            id: '0000000' + index + '-0000-4000-8000-' + (i + 1).toString().padStart(12, '0'),
            label: String.fromCharCode(65 + row) + (column + 1).toString().padStart(2, '0'),
            tier: row < 5 ? 'Front rows' : row < 18 ? 'Stalls' : 'Balcony',
            amount: row < 5 ? 48 : row < 18 ? 35 : 22,
            currency: 'JOD',
            status,
            holdExpiresAt: status === 'Held' ? new Date(Date.now() + 600000).toISOString() : null,
            revision: '0000000000000001',
          } as Seat;
        }),
      ),
    );
    const seat = this.seats.get(EVENT_ID)!.find((s) => s.label === 'K08')!;
    seat.status = 'Held';
    this.orders.set(ORDER_ID, {
      owner: USER_ID,
      detail: {
        event: events[0],
        seatLabel: seat.label,
        tier: seat.tier,
        order: {
          orderId: ORDER_ID,
          holdId: randomUUID(),
          seatId: seat.id,
          expiresAt: new Date(Date.now() + 600000).toISOString(),
          amount: seat.amount,
          currency: 'JOD',
          status: 'Pending',
        },
      },
    });
  }
}
export async function mountApi(
  context: BrowserContext,
  options: FixtureOptions = {},
  state = new FixtureState(),
): Promise<FixtureState> {
  const userId = options.userId || USER_ID;
  let signed = options.signedIn !== false;
  const auth = () => ({
    accessToken: 'fixture-token-' + userId,
    expiresAt: new Date(Date.now() + 300000).toISOString(),
    user: { id: userId, displayName: 'Lina Haddad', role: options.role || 'Organizer' },
  });
  const json = (route: Route, body: unknown, status = 200) => route.fulfill({ status, json: body });
  const failure = (route: Route, status: number, title: string, code = '') =>
    json(route, { title, status, code }, status);
  await context.route('**/hubs/**', (route) => route.abort());
  await context.route('**/api/v1/**', async (route) => {
    const request = route.request(),
      url = new URL(request.url()),
      path = url.pathname.replace('/api/v1', ''),
      method = request.method();
    const key = request.headers()['idempotency-key'];
    state.calls.push({ path, method, key });
    if (path === '/system/time') return json(route, { utcNow: new Date().toISOString() });
    if (path === '/auth/refresh')
      return signed ? json(route, auth()) : failure(route, 401, 'No session.');
    if (path === '/auth/logout') {
      signed = false;
      return route.fulfill({ status: 204 });
    }
    if (path === '/auth/login' || path === '/auth/register') {
      const body = request.postDataJSON();
      if (body.email === 'wrong@example.test')
        return failure(route, 401, 'Email or password did not match.');
      signed = true;
      return json(route, auth());
    }
    if (path === '/events') {
      if (options.failEvents) return failure(route, 503, 'The programme is unavailable.');
      const q = (url.searchParams.get('q') || '').toLowerCase();
      return json(route, {
        items: options.emptyEvents
          ? []
          : events.filter((e) => (e.title + ' ' + e.venue).toLowerCase().includes(q)),
        nextCursor: null,
      });
    }
    const eventMatch = /^\/events\/([^/]+)(?:\/(seats|holds|group-holds))?$/.exec(path);
    if (eventMatch) {
      const event = events.find((e) => e.id === eventMatch[1]);
      if (!event) return failure(route, 404, 'Event not found.');
      const seats = state.seats.get(event.id)!;
      if (eventMatch[2] === 'seats') return json(route, { eventId: event.id, seats });
      if (eventMatch[2] === 'holds' || eventMatch[2] === 'group-holds') {
        if (!signed) return failure(route, 401, 'Sign in first.');
        const body = request.postDataJSON();
        const ids: string[] = body.seatIds || [body.seatId];
        const selected = seats.filter((s) => ids.includes(s.id));
        const seat = selected[0];
        const identity = userId + ':hold:' + key;
        if (state.keys.has(identity)) return json(route, state.keys.get(identity), 201);
        if (
          !seat ||
          selected.length !== ids.length ||
          selected.some((s) => s.status !== 'Available')
        )
          return failure(
            route,
            409,
            'Another customer just reserved this seat. Choose another seat.',
            'seat.unavailable',
          );
        const expiry = new Date(Date.now() + 600000).toISOString();
        for (const item of selected) {
          item.status = 'Held';
          item.revision = '0000000000000002';
          item.holdExpiresAt = expiry;
        }
        const receipt: BookingReceipt = {
          orderId: randomUUID(),
          holdId: randomUUID(),
          seatId: seat.id,
          expiresAt: expiry,
          seats: selected.map((s) => ({
            seatId: s.id,
            label: s.label,
            tier: s.tier,
            amount: s.amount,
            currency: s.currency,
          })),
          amount: selected.reduce((sum, s) => sum + s.amount, 0),
          currency: seat.currency,
          status: 'Pending',
        };
        state.orders.set(receipt.orderId, {
          owner: userId,
          detail: {
            order: receipt,
            event,
            seatLabel: selected.map((s) => s.label).join(', '),
            tier: seat.tier,
          },
        });
        state.keys.set(identity, receipt);
        state.holds++;
        return json(route, receipt, 201);
      }
      return json(route, event);
    }
    if (!signed) return failure(route, 401, 'Sign in first.');
    const orderMatch = /^\/orders\/([^/]+)\/(details|payment)$/.exec(path);
    if (orderMatch) {
      const stored = state.orders.get(orderMatch[1]);
      if (!stored || stored.owner !== userId) return failure(route, 404, 'Order not found.');
      if (orderMatch[2] === 'details') {
        const detail = structuredClone(stored.detail);
        if (options.expired) detail.order.expiresAt = new Date(Date.now() - 10000).toISOString();
        return json(route, detail);
      }
      if (options.paymentFailure) {
        options.paymentFailure = false;
        return failure(route, 503, 'Payment confirmation is temporarily unavailable.');
      }
      if (stored.detail.order.status !== 'Paid') {
        stored.detail.order.status = 'Paid';
        state.paid++;
        for (const seat of state.seats
          .get(stored.detail.event.id)!
          .filter((s) =>
            (
              stored.detail.order.seats?.map((line) => line.seatId) || [stored.detail.order.seatId]
            ).includes(s.id),
          )) {
          seat.status = 'Sold';
          seat.revision = '0000000000000003';
        }
      }
      return json(route, stored.detail.order);
    }
    if (path === '/tickets') {
      const initial: TicketView[] = options.emptyTickets
        ? []
        : [
            {
              orderId: '55555555-5555-4555-8555-555555555555',
              event: events[0],
              seatLabel: 'B14',
              tier: 'Front rows',
              amount: 48,
              currency: 'JOD',
              ready: !options.preparing,
              qrPayload: options.preparing
                ? null
                : 'TF1.55555555555545558555555555555555.' + 'A'.repeat(64),
            },
          ];
      for (const [id, item] of state.orders) {
        if (item.owner === userId && item.detail.order.status === 'Paid')
          initial.push({
            orderId: id,
            event: item.detail.event,
            seatLabel: item.detail.seatLabel,
            seats: item.detail.order.seats,
            tier: item.detail.tier,
            amount: item.detail.order.amount,
            currency: item.detail.order.currency,
            ready: true,
            qrPayload: 'TF1.' + id.replaceAll('-', '') + '.' + 'B'.repeat(64),
          });
      }
      return json(route, initial);
    }
    if (path === '/notifications')
      return json(
        route,
        options.emptyTickets
          ? []
          : [
              {
                orderId: '55555555-5555-4555-8555-555555555555',
                message: 'Your booking is confirmed.',
                createdAt: new Date().toISOString(),
              },
            ],
      );
    if (/^\/tickets\/[^/]+\/download$/.test(path))
      return route.fulfill({
        contentType: 'application/pdf',
        body: '%PDF-1.4 fixture receipt',
        headers: { 'content-disposition': 'attachment; filename=receipt.pdf' },
      });
    if (path === '/organizer/dashboard') {
      const tiers = [...state.seats].flatMap(([eventId, seats]) =>
        [...new Set(seats.map((s) => s.tier))].map((tier) => {
          const items = seats.filter((s) => s.tier === tier);
          return {
            eventId,
            tier,
            currency: 'JOD',
            capacity: items.length,
            sold: items.filter((s) => s.status === 'Sold').length,
          };
        }),
      );
      const sold = [...state.seats.values()].flat().filter((s) => s.status === 'Sold');
      const sales = Array.from({ length: 30 }, (_, i) => ({
        day: new Date(Date.now() - (29 - i) * 86400000).toISOString().slice(0, 10) + 'T00:00:00',
        currency: 'JOD',
        amount: i % 4 === 0 ? 0 : 83 * ((i % 3) + 1),
        tickets: i % 4 === 0 ? 0 : 2 * ((i % 3) + 1),
      }));
      return json(route, {
        events: [
          ...events.map((event) => ({ event, status: 'Published' })),
          ...state.drafts.map((event) => ({ event, status: 'Draft' })),
        ],
        tiers,
        revenue: [
          { currency: 'JOD', amount: sold.reduce((n, s) => n + s.amount, 0), tickets: sold.length },
        ],
        sales,
      });
    }
    if (path === '/organizer/events' && method === 'POST') {
      const body = request.postDataJSON();
      const event = {
        id: randomUUID(),
        slug: body.slug,
        title: body.title,
        venue: body.venue,
        startsAt: body.startsAt,
      };
      state.drafts.push(event);
      return json(route, event, 201);
    }
    if (path.endsWith('/publish')) return json(route, state.drafts[0] || events[0]);
    if (path === '/organizer/tickets/validate')
      return request.postDataJSON().code.startsWith('TF1.')
        ? json(route, {
            orderId: ORDER_ID,
            event: events[0],
            seatLabel: 'B14',
            tier: 'Front rows',
            amount: 48,
            currency: 'JOD',
            ready: true,
            qrPayload: null,
          })
        : failure(route, 404, 'No valid ticket for your event was found.');
    if (path === '/reports' && method === 'POST')
      return json(
        route,
        { id: 'report-1', status: 'Queued', createdAt: new Date().toISOString(), failure: null },
        202,
      );
    if (path === '/reports/report-1')
      return json(route, {
        id: 'report-1',
        status: ++state.reportChecks >= 2 ? 'Ready' : 'Queued',
        createdAt: new Date().toISOString(),
        failure: null,
      });
    if (path === '/reports/report-1/download')
      return route.fulfill({
        contentType: 'text/csv',
        body: 'Week,Currency,GrossRevenue\n2026-11-01,JOD,35.000\n',
      });
    return failure(route, 404, 'Fixture route not found: ' + path);
  });
  return state;
}
