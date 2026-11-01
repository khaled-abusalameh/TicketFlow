import { afterNextRender, computed, DestroyRef, inject, Injectable, signal } from '@angular/core';
import type { HubConnection } from '@microsoft/signalr';
import { Api } from './api';
import { Seat, SeatMap } from './contracts';
import { Session } from './session';
export function mergeSeat(current: Seat, incoming: Seat): Seat {
  if (
    current.id !== incoming.id ||
    incoming.revision < current.revision ||
    (current.status === 'Sold' && incoming.status !== 'Sold')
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
  readonly selectedId = signal('');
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
    this.selectedId.set('');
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
    if (this.seats().some((s) => s.id === id && s.status === 'Available')) this.selectedId.set(id);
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
