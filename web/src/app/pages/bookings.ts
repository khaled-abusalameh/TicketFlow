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
import { HttpErrorResponse } from '@angular/common/http';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Appearance } from '../core/appearance';
import { CancellationApi } from '../core/cancellation-api';
import { problem } from '../core/api';
import { BookingManagement } from '../generated/models';
@Component({
  selector: 'app-bookings',
  imports: [FormsModule, RouterLink],
  templateUrl: './bookings.html',
  styleUrl: './bookings.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Bookings {
  readonly ui = inject(Appearance);
  private readonly api = inject(CancellationApi);
  readonly rows = signal<BookingManagement[]>([]);
  readonly selected = signal<BookingManagement | null>(null);
  readonly busy = signal(false);
  readonly loading = signal(true);
  readonly error = signal('');
  readonly confirmError = signal('');
  readonly notice = signal('');
  readonly confirmation = viewChild<ElementRef<HTMLDialogElement>>('confirmation');
  lookupId = inject(ActivatedRoute).snapshot.paramMap.get('id') || '';
  reason = '';
  cancelSeatId = '';
  private intent = { orderId: '', seatId: '', reason: '', key: '' };
  private polling = false;
  constructor() {
    void this.load();
    const destroy = inject(DestroyRef);
    afterNextRender(() => {
      const timer = setInterval(() => {
        if (
          !this.busy() &&
          !this.polling &&
          (this.pending(this.selected()) || this.rows().some((r) => this.pending(r)))
        ) {
          this.polling = true;
          void this.refresh().finally(() => (this.polling = false));
        }
      }, 5000);
      destroy.onDestroy(() => clearInterval(timer));
    });
  }
  pending(row: BookingManagement | null): boolean {
    return (
      row?.status === 'RefundPending' ||
      !!row?.seatStatuses?.some((s) => s.status === 'RefundPending')
    );
  }
  canCancelAny(row: BookingManagement): boolean {
    return row.canCancel || !!row.seatStatuses?.some((s) => s.canCancel);
  }
  eligible(): boolean {
    const row = this.selected();
    return (
      !!row &&
      (this.cancelSeatId
        ? !!row.seatStatuses?.some((s) => s.seatId === this.cancelSeatId && s.canCancel)
        : row.canCancel)
    );
  }
  targetSeats() {
    return (
      this.selected()?.seats.filter((s) => !this.cancelSeatId || s.seatId === this.cancelSeatId) ||
      []
    );
  }
  refundAmount(): number {
    return this.selected()?.status === 'Paid'
      ? this.targetSeats().reduce((sum, s) => sum + s.amount, 0)
      : 0;
  }
  async load(): Promise<void> {
    this.loading.set(true);
    await this.refresh();
    if (this.lookupId) await this.open(this.lookupId);
    this.loading.set(false);
  }
  async refresh(): Promise<void> {
    this.error.set('');
    try {
      this.rows.set(await this.api.mine());
      const id = this.selected()?.orderId;
      if (id) {
        const pending = this.pending(this.selected());
        const updated = await this.api.get(id);
        this.selected.set(updated);
        if (pending && !this.pending(updated))
          this.notice.set(
            this.ui.t(
              'Simulated refund confirmed. Review the receipt and individual seat statuses below.',
              'تم تأكيد الاسترجاع التجريبي. راجع الإيصال وحالة كل مقعد بالأسفل.',
            ),
          );
      }
    } catch (e) {
      this.error.set(problem(e, this.ui, 'Booking status'));
    }
  }
  async open(id: string): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set('');
    this.notice.set('');
    this.selected.set(null);
    this.reason = '';
    this.cancelSeatId = '';
    try {
      const row = await this.api.get(id.trim());
      this.selected.set(row);
      if (!row.canCancel)
        this.cancelSeatId = row.seatStatuses?.find((s) => s.canCancel)?.seatId || '';
    } catch (e) {
      this.error.set(problem(e, this.ui, 'Booking access'));
    } finally {
      this.busy.set(false);
    }
  }
  review(): void {
    const selected = this.selected();
    if (
      !selected ||
      !this.eligible() ||
      this.reason.trim().length < 5 ||
      this.reason.trim().length > 300 ||
      this.busy()
    )
      return;
    if (
      this.intent.orderId !== selected.orderId ||
      this.intent.reason !== this.reason.trim() ||
      this.intent.seatId !== this.cancelSeatId
    )
      this.intent = {
        orderId: selected.orderId,
        seatId: this.cancelSeatId,
        reason: this.reason.trim(),
        key: crypto.randomUUID(),
      };
    this.confirmError.set('');
    this.confirmation()?.nativeElement.showModal();
  }
  close(event?: Event): void {
    if (this.busy()) {
      event?.preventDefault();
      return;
    }
    this.confirmation()?.nativeElement.close();
  }
  async confirm(): Promise<void> {
    if (this.busy() || !this.intent.key) return;
    this.busy.set(true);
    this.confirmError.set('');
    try {
      const result = await this.api.cancel(
        this.intent.orderId,
        this.intent.reason,
        this.intent.key,
        this.intent.seatId || undefined,
      );
      this.selected.set(result);
      this.cancelSeatId = result.canCancel
        ? ''
        : result.seatStatuses?.find((s) => s.canCancel)?.seatId || '';
      this.rows.update((rows) => rows.map((r) => (r.orderId === result.orderId ? result : r)));
      this.confirmation()?.nativeElement.close();
      this.notice.set(
        this.intent.seatId
          ? this.ui.t(
              result.seatStatuses?.find((s) => s.seatId === this.intent.seatId)?.status ===
                'RefundPending'
                ? 'Seat cancellation accepted. Its refund is pending; other seats remain usable.'
                : 'Seat refund confirmed and its chair released. Other seats are unchanged.',
              result.seatStatuses?.find((s) => s.seatId === this.intent.seatId)?.status ===
                'RefundPending'
                ? 'تم قبول إلغاء المقعد واسترجاعه قيد المعالجة. باقي المقاعد بتظل صالحة.'
                : 'تم تأكيد استرجاع المقعد وتحريره. باقي المقاعد بدون تغيير.',
            )
          : result.status === 'RefundPending'
            ? this.ui.t(
                'Cancellation accepted. Refund pending; seats stay reserved until confirmation. This page updates automatically.',
                'تم قبول الإلغاء. الاسترجاع قيد المعالجة، والمقاعد بتظل محجوزة لحد التأكيد. الصفحة بتتحدث تلقائيًا.',
              )
            : this.ui.t(
                'Booking cancelled. All seats have been released.',
                'تم إلغاء الحجز وتحرير كل المقاعد.',
              ),
      );
    } catch (e) {
      this.confirmError.set(
        problem(e, this.ui, 'Cancellation') +
          (e instanceof HttpErrorResponse && [400, 401, 403, 404, 409].includes(e.status)
            ? ''
            : ' ' +
              this.ui.t(
                'The request may have been recorded. Retry the same request, or close and refresh its status before taking another action.',
                'ممكن يكون الطلب تسجّل. أعد نفس الطلب، أو أغلق وحدّث حالته قبل أي إجراء ثاني.',
              )),
      );
    } finally {
      this.busy.set(false);
    }
  }
  status(value: string): string {
    const names: Record<string, [string, string]> = {
      Admitted: ['Entry recorded', 'تم تسجيل الدخول'],
      Pending: ['Unpaid hold', 'حجز مؤقت غير مدفوع'],
      Paid: ['Paid', 'مدفوع'],
      Cancelled: ['Cancelled', 'ملغي'],
      Expired: ['Expired', 'منتهي'],
      RefundPending: ['Refund pending', 'بانتظار الاسترجاع'],
      Refunded: ['Simulated refund confirmed', 'تم تأكيد الاسترجاع التجريبي'],
    };
    const name = names[value];
    return name ? this.ui.t(...name) : value;
  }
  blocked(value: string | null | undefined): string {
    return value === 'partial_cancellation'
      ? this.ui.t(
          'Manage remaining seats individually after a partial cancellation.',
          'بعد الإلغاء الجزئي، بتقدر تلغي المقاعد المتبقية كل واحد لحاله.',
        )
      : value === 'admitted'
        ? this.ui.t(
            'Entry was recorded. The whole booking cannot be cancelled. Unused seats can be managed individually.',
            'تم تسجيل الدخول. الحجز كامل ما بنلغى. بتقدر تدير المقاعد اللي ما دخل أصحابها كل واحد لحاله.',
          )
        : value === 'event_started'
          ? this.ui.t(
              'The event has started. Contact an authorized organizer or venue manager for an unused booking.',
              'بدأت الفعالية. تواصل مع المنظّم أو مدير المسرح المخوّل بخصوص الحجز غير المستخدم.',
            )
          : this.ui.t('This booking is closed for cancellation.', 'هذا الحجز غير متاح للإلغاء.');
  }
}
