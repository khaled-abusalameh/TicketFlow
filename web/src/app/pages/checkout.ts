import {
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  inject,
  signal,
} from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Api, problem } from '../core/api';
import { Appearance } from '../core/appearance';
import { OrderDetails } from '../core/contracts';
import { ServerClock } from '../core/server-clock';
import { Icon } from '../shared/icon';
@Component({
  selector: 'app-checkout',
  imports: [RouterLink, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './checkout.html',
  styleUrl: './checkout.css',
})
export class Checkout {
  readonly ui = inject(Appearance);
  private readonly api = inject(Api);
  private readonly clock = inject(ServerClock);
  private readonly route = inject(ActivatedRoute);
  readonly details = signal<OrderDetails | null>(null);
  readonly loading = signal(true);
  readonly busy = signal(false);
  readonly error = signal('');
  readonly paymentError = signal('');
  readonly now = signal(Date.now());
  readonly celebrated = signal(false);
  readonly remaining = computed(() =>
    this.clock.remainingSeconds(this.details()?.order.expiresAt || '', this.now()),
  );
  readonly countdown = computed(
    () =>
      Math.floor(this.remaining() / 60)
        .toString()
        .padStart(2, '0') +
      ':' +
      (this.remaining() % 60).toString().padStart(2, '0'),
  );
  readonly id = this.route.snapshot.paramMap.get('id')!;
  private readonly key = this.paymentKey();
  constructor() {
    const timer = setInterval(() => this.now.set(Date.now()), 1000);
    inject(DestroyRef).onDestroy(() => clearInterval(timer));
    void this.load();
  }
  async load(): Promise<void> {
    this.loading.set(true);
    this.error.set('');
    try {
      const started = Date.now();
      const time = this.api
        .time()
        .then((value) => this.clock.synchronize(value.utcNow, started, Date.now()));
      const [detail] = await Promise.all([this.api.order(this.id), time]);
      this.now.set(Date.now());
      this.details.set(detail);
    } catch (error) {
      this.error.set(problem(error, this.ui, 'Checkout'));
    } finally {
      this.loading.set(false);
    }
  }
  async pay(): Promise<void> {
    if (
      this.busy() ||
      !this.details() ||
      this.remaining() <= 0 ||
      this.details()!.order.status !== 'Pending'
    )
      return;
    this.busy.set(true);
    this.paymentError.set('');
    try {
      const order = await this.api.pay(this.id, this.key);
      this.details.update((value) => (value ? { ...value, order } : value));
      this.celebrated.set(order.status === 'Paid');
    } catch (error) {
      this.paymentError.set(problem(error, this.ui, 'Payment confirmation'));
    } finally {
      this.busy.set(false);
    }
  }
  private paymentKey(): string {
    const storage = 'tf-payment:' + this.id;
    try {
      const old = sessionStorage.getItem(storage);
      if (old && /^[\da-f-]{36}$/i.test(old)) return old;
      const key = crypto.randomUUID();
      sessionStorage.setItem(storage, key);
      return key;
    } catch {
      return crypto.randomUUID();
    }
  }
}
