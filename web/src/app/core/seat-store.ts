import { afterNextRender, computed, DestroyRef, inject, Injectable, signal } from '@angular/core';
import type { HubConnection } from '@microsoft/signalr';
import { Api } from './api';
import { Seat, SeatMap } from './contracts';
import { Session } from './session';
export function mergeSeat(current: Seat, incoming: Seat): Seat {
  if (
    current.id !== incoming.id ||
    incoming.revision < current.revision ||
    (current.status === 'Sold' &&
      incoming.status !== 'Sold' &&
      incoming.revision <= current.revision)
  )
    return current;
  return incoming;
}
@Injectable()
export class SeatStore {
  private readonly api = inject(Api);
  private readonly session = inject(Session);
  private readonly destroy = inject(DestroyRef);
  readonly seats = signal<Seat[]>([]);
  readonly selectedIds = signal<string[]>([]);
  readonly selectedId = computed(() => this.selectedIds()[0] || '');
  readonly selection = computed(() =>
    this.seats().filter((seat) => this.selectedIds().includes(seat.id)),
  );
  readonly selectionIssue = signal<'limit' | 'currency' | ''>('');
  readonly total = computed(() => this.selection().reduce((sum, seat) => sum + seat.amount, 0));
  readonly available = computed(
    () =>
      this.selection().length > 0 && this.selection().every((seat) => seat.status === 'Available'),
  );
  readonly selected = computed(() => this.seats().find((s) => s.id === this.selectedId()) || null);
  readonly connection = signal<'live' | 'reconnecting' | 'polling'>('polling');
  private id = '';
  private hub?: HubConnection;
  private disposed = false;
  private polling = false;
  private generation = 0;
  constructor() {
    afterNextRender(() => {
      const timer = setInterval(() => {
        if (this.id && !this.polling) {
          this.polling = true;
          void this.refresh().finally(() => (this.polling = false));
        }
      }, 5000);
      this.destroy.onDestroy(() => clearInterval(timer));
    });
    this.destroy.onDestroy(() => {
      this.disposed = true;
      this.generation++;
      void this.hub?.stop();
    });
  }
  async open(id: string): Promise<void> {
    const generation = ++this.generation;
    this.id = id;
    this.selectedIds.set([]);
    this.selectionIssue.set('');
    this.seats.set([]);
    this.connection.set('polling');
    await this.hub?.stop();
    this.hub = undefined;
    const map = await this.api.seats(id);
    if (generation !== this.generation || this.disposed) return;
    this.seats.set(map.seats);
  }
  async connect(): Promise<void> {
    const generation = this.generation;
    if (!(await this.session.ensure()) || this.disposed || generation !== this.generation) return;
    try {
      const { HubConnectionBuilder, LogLevel } = await import('@microsoft/signalr');
      if (this.disposed || generation !== this.generation) return;
      const hub = new HubConnectionBuilder()
        .withUrl('/hubs/seats', { accessTokenFactory: () => this.session.accessToken() })
        .withAutomaticReconnect([0, 2000, 5000, 10000])
        .configureLogging(LogLevel.None)
        .build();
      this.hub = hub;
      const resync = async () => {
        const map = await hub.invoke<SeatMap>('JoinEvent', this.id);
        if (generation === this.generation && !this.disposed) {
          this.apply(map.seats);
          this.connection.set('live');
        }
      };
      hub.on('SeatChanged', (change: { eventId: string; seat: Seat }) => {
        if (change.eventId === this.id && !this.disposed) this.apply([change.seat]);
      });
      hub.onreconnecting(() => this.connection.set('reconnecting'));
      hub.onreconnected(() => resync().catch(() => this.connection.set('polling')));
      hub.onclose(() => {
        if (!this.disposed) this.connection.set('polling');
      });
      await hub.start();
      if (this.disposed || generation !== this.generation) {
        await hub.stop();
        return;
      }
      await resync();
    } catch {
      if (!this.disposed) this.connection.set('polling');
    }
  }
  select(id: string): void {
    this.selectionIssue.set('');
    if (this.selectedIds().includes(id)) {
      this.selectedIds.update((ids) => ids.filter((value) => value !== id));
      return;
    }
    const seat = this.seats().find((s) => s.id === id && s.status === 'Available');
    if (!seat) return;
    if (this.selectedIds().length >= 10) {
      this.selectionIssue.set('limit');
      return;
    }
    if (this.selection().some((s) => s.currency !== seat.currency)) {
      this.selectionIssue.set('currency');
      return;
    }
    this.selectedIds.update((ids) => [...ids, id]);
  }
  async refresh(): Promise<void> {
    const id = this.id;
    if (!id) return;
    try {
      const map = await this.api.seats(id);
      if (id === this.id && !this.disposed) this.apply(map.seats);
    } catch {
      if (!this.disposed) this.connection.set('reconnecting');
    }
  }
  private apply(incoming: Seat[]): void {
    const changes = new Map(incoming.map((s) => [s.id, s]));
    this.seats.update((current) =>
      current.map((seat) => (changes.has(seat.id) ? mergeSeat(seat, changes.get(seat.id)!) : seat)),
    );
  }
}
