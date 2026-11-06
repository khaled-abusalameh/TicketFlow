import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Appearance } from '../core/appearance';
import { EventCancellationApi } from '../core/event-cancellation-api';
import { problem } from '../core/api';
import { EventCancellationView, ManagedCancellationEvent } from '../generated/models';
@Component({
  selector: 'app-event-cancellations',
  imports: [FormsModule, RouterLink],
  templateUrl: './event-cancellations.html',
  styleUrls: ['./bookings.css', './event-cancellations.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class EventCancellations {
  readonly ui = inject(Appearance);
  private readonly api = inject(EventCancellationApi);
  private readonly router = inject(Router);
  readonly events = signal<ManagedCancellationEvent[]>([]);
  readonly selected = signal<EventCancellationView | null>(null);
  readonly busy = signal(false);
  readonly loading = signal(true);
  readonly error = signal('');
  readonly confirmError = signal('');
  readonly confirmation = viewChild<ElementRef<HTMLDialogElement>>('confirmation');
  eventId = inject(ActivatedRoute).snapshot.queryParamMap.get('event') || '';
  reason = '';
  private intent = { eventId: '', reason: '', key: '' };
  private polling = false;
  private revision = 0;
  constructor() {
    void this.load();
    const destroy = inject(DestroyRef);
    afterNextRender(() => {
      const timer = setInterval(() => {
        if (this.selected()?.status === 'Processing' && !this.busy() && !this.polling) {
          this.polling = true;
          void this.refresh().finally(() => (this.polling = false));
        }
      }, 10000);
      destroy.onDestroy(() => clearInterval(timer));
    });
  }
  async load() {
    try {
      this.events.set(await this.api.list());
      if (this.eventId) await this.open();
    } catch (e) {
      this.error.set(problem(e, this.ui, 'Event access'));
    } finally {
      this.loading.set(false);
    }
  }
  async open() {
    if (this.busy() || !this.eventId) return;
    this.revision++;
    this.busy.set(true);
    this.selected.set(null);
    this.error.set('');
    this.reason = '';
    try {
      this.selected.set(await this.api.get(this.eventId));
      await this.router.navigate([], { queryParams: { event: this.eventId }, replaceUrl: true });
    } catch (e) {
      this.error.set(problem(e, this.ui, 'Event access'));
    } finally {
      this.busy.set(false);
    }
  }
  async refresh(offset?: number) {
    const current = this.selected();
    if (!current || this.busy()) return;
    const revision = ++this.revision;
    try {
      const next = await this.api.get(current.event.id, offset ?? current.offset);
      if (revision === this.revision && this.selected()?.event.id === next.event.id) {
        this.selected.set(next);
        this.error.set('');
      }
    } catch (e) {
      if (revision === this.revision) this.error.set(problem(e, this.ui, 'Refund progress'));
    }
  }
  review() {
    this.confirmError.set('');
    this.confirmation()?.nativeElement.showModal();
  }
  close() {
    if (!this.busy()) this.confirmation()?.nativeElement.close();
  }
  async confirm() {
    const row = this.selected();
    const reason = this.reason.trim();
    if (!row?.canCancel || this.busy() || reason.length < 5 || reason.length > 300) return;
    if (this.intent.eventId !== row.event.id || this.intent.reason !== reason)
      this.intent = { eventId: row.event.id, reason, key: crypto.randomUUID() };
    this.revision++;
    this.busy.set(true);
    this.confirmError.set('');
    try {
      this.selected.set(await this.api.cancel(row.event.id, reason, this.intent.key));
      this.confirmation()?.nativeElement.close();
    } catch (e) {
      this.confirmError.set(problem(e, this.ui, 'Event cancellation'));
    } finally {
      this.busy.set(false);
    }
  }
  status(value: string) {
    const labels: Record<string, [string, string]> = {
      Preview: ['Review before cancellation', 'مراجعة قبل الإلغاء'],
      Processing: ['Refunds in progress', 'الاسترجاعات قيد المعالجة'],
      Completed: ['Completed', 'مكتمل'],
      Queued: ['Queued', 'بانتظار المعالجة'],
      RefundPending: ['Refund pending', 'بانتظار تأكيد الاسترجاع'],
      Retrying: ['Retrying automatically', 'إعادة المحاولة تلقائياً'],
    };
    const pair = labels[value];
    return pair ? this.ui.t(...pair) : value;
  }
  blocked(value: string | null | undefined) {
    return value === 'admitted'
      ? this.ui.t(
          'A ticket has already entered. This event cannot be cancelled.',
          'دخلت تذكرة بالفعل؛ لا يمكن إلغاء الفعالية.',
        )
      : value === 'event_started'
        ? this.ui.t(
            'This event has started and cannot be cancelled here.',
            'بدأ موعد الفعالية ولا يمكن إلغاؤها هنا.',
          )
        : this.ui.t(
            'This event is not eligible for cancellation.',
            'هذه الفعالية غير مؤهلة للإلغاء.',
          );
  }
}
