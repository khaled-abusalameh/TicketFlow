import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  inject,
  signal,
} from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Api, problem } from '../core/api';
import { Appearance } from '../core/appearance';
import { EventDetails } from '../core/contracts';
import { Session } from '../core/session';
import { SeatStore } from '../core/seat-store';
import { SeatMapComponent } from '../shared/seat-map';
import { Icon } from '../shared/icon';
@Component({
  selector: 'app-event',
  imports: [RouterLink, SeatMapComponent, Icon],
  providers: [SeatStore],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './event.html',
  styleUrl: './event.css',
})
export class EventPage {
  readonly ui = inject(Appearance);
  readonly store = inject(SeatStore);
  readonly session = inject(Session);
  private readonly api = inject(Api);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  readonly event = signal<EventDetails | null>(null);
  readonly loading = signal(true);
  readonly error = signal('');
  readonly bookingError = signal('');
  readonly busy = signal(false);
  private request = 0;
  private browser = false;
  constructor() {
    afterNextRender(() => {
      this.browser = true;
      if (this.event()) void this.store.connect();
    });
    this.route.paramMap
      .pipe(takeUntilDestroyed(inject(DestroyRef)))
      .subscribe(() => void this.load());
  }
  async load(): Promise<void> {
    const id = this.route.snapshot.paramMap.get('id')!;
    const request = ++this.request;
    this.loading.set(true);
    this.error.set('');
    try {
      const [event] = await Promise.all([this.api.event(id), this.store.open(id)]);
      if (request !== this.request) return;
      this.event.set(event);
      const selected = this.route.snapshot.queryParamMap.get('seat');
      const selectedMany = this.route.snapshot.queryParamMap.get('seats');
      for (const id of (selectedMany || selected || '').split(',').filter(Boolean).slice(0, 10))
        this.store.select(id);
      if (this.browser) void this.store.connect();
    } catch (error) {
      if (request === this.request) this.error.set(problem(error, this.ui, 'This event'));
    } finally {
      if (request === this.request) this.loading.set(false);
    }
  }
  async reserve(): Promise<void> {
    const seats = this.store.selection(),
      event = this.event();
    if (!event || this.busy() || !this.store.available()) return;
    const seatIds = seats.map((seat) => seat.id).sort();
    this.busy.set(true);
    this.bookingError.set('');
    try {
      if (!(await this.session.ensure())) {
        await this.router.navigate(['/login'], {
          queryParams: { returnUrl: '/events/' + event.id + '?seats=' + seatIds.join(',') },
        });
        return;
      }
      const storageKey = 'tf-hold:' + event.id + ':' + seatIds.join(',');
      let key: string = crypto.randomUUID();
      try {
        const saved = JSON.parse(sessionStorage.getItem(storageKey) || 'null') as {
          key: string;
          at: number;
        } | null;
        if (saved && Date.now() - saved.at < 600000) key = saved.key;
        else sessionStorage.setItem(storageKey, JSON.stringify({ key, at: Date.now() }));
      } catch {
        /* SQL/provider idempotency remains authoritative. */
      }
      const held = await this.api.holdMany(event.id, seatIds, key);
      await this.router.navigate(['/checkout', held.orderId]);
    } catch (error) {
      this.bookingError.set(problem(error, this.ui, 'Seat reservation'));
      await this.store.refresh();
    } finally {
      this.busy.set(false);
    }
  }
}
