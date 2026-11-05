import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import { Api } from '../core/api';
import { Appearance } from '../core/appearance';
import { NotificationView, TicketView } from '../core/contracts';
import { Tickets } from './tickets';

describe('Independent ticket and notification delivery', () => {
  afterEach(() => {
    TestBed.resetTestingModule();
    vi.useRealTimers();
  });

  it('keeps polling ready tickets for admission updates and stops on destruction', async () => {
    vi.useFakeTimers();
    const ticket: TicketView = {
      orderId: 'order-1',
      ready: true,
      qrPayload: 'test',
      seatLabel: 'A01',
      tier: 'Stalls',
      amount: 35,
      currency: 'JOD',
      event: {
        id: 'event-1',
        slug: 'race',
        title: 'Race',
        venue: 'Amman',
        startsAt: '2026-11-17T18:00:00Z',
      },
    };
    const note: NotificationView = {
      orderId: ticket.orderId,
      message: 'Confirmed',
      createdAt: ticket.event.startsAt,
    };
    const api = {
      tickets: vi.fn().mockResolvedValue([ticket]),
      notifications: vi.fn().mockResolvedValueOnce([]).mockResolvedValue([note]),
    };
    TestBed.configureTestingModule({
      providers: [
        { provide: Api, useValue: api },
        { provide: Appearance, useValue: {} },
      ],
    });
    const page = TestBed.runInInjectionContext(() => new Tickets());
    await vi.advanceTimersByTimeAsync(0);
    expect(page.tickets()[0].ready).toBe(true);
    expect(page.notes()).toEqual([]);
    await vi.advanceTimersByTimeAsync(3000);
    expect(page.notes()).toEqual([note]);
    await vi.advanceTimersByTimeAsync(9000);
    expect(api.notifications).toHaveBeenCalledTimes(5);
    TestBed.resetTestingModule();
    await vi.advanceTimersByTimeAsync(9000);
    expect(api.notifications).toHaveBeenCalledTimes(5);
  });
});
