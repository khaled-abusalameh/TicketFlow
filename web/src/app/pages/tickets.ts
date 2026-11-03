import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api, problem } from '../core/api';
import { Appearance } from '../core/appearance';
import { NotificationView, TicketView } from '../core/contracts';
import { Icon } from '../shared/icon';
import { Qr } from '../shared/qr';
@Component({
  selector: 'app-tickets',
  imports: [RouterLink, Icon, Qr],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './tickets.html',
  styleUrl: './tickets.css',
})
export class Tickets {
  readonly ui = inject(Appearance);
  private readonly api = inject(Api);
  readonly tickets = signal<TicketView[]>([]);
  readonly notes = signal<NotificationView[]>([]);
  readonly loading = signal(true);
  readonly error = signal('');
  readonly actionError = signal('');
  readonly downloading = signal('');
  readonly printing = signal('');
  private refreshing = false;
  private disposed = false;
  constructor() {
    void this.load();
    const timer = setInterval(() => {
      // Ticket and notification are independent worker projections and may arrive in either order.
      if (
        !this.refreshing &&
        this.tickets().some((t) => !t.ready || !this.notes().some((n) => n.orderId === t.orderId))
      )
        void this.load(false);
    }, 3000);
    inject(DestroyRef).onDestroy(() => {
      clearInterval(timer);
      this.disposed = true;
    });
  }
  async load(initial = true): Promise<void> {
    this.refreshing = true;
    if (initial) {
      this.loading.set(true);
      this.error.set('');
    }
    try {
      const [tickets, notes] = await Promise.all([this.api.tickets(), this.api.notifications()]);
      if (!this.disposed) {
        this.tickets.set(tickets);
        this.notes.set(notes);
      }
    } catch (error) {
      if (!this.disposed) this.error.set(problem(error, this.ui, 'Your ticket collection'));
    } finally {
      this.refreshing = false;
      if (!this.disposed) this.loading.set(false);
    }
  }
  async download(ticket: TicketView): Promise<void> {
    this.downloading.set(ticket.orderId);
    this.actionError.set('');
    try {
      await this.api.downloadTicket(ticket.orderId, 'ticket-' + ticket.orderId + '.pdf');
    } catch (error) {
      this.actionError.set(problem(error, this.ui, 'Ticket download'));
    } finally {
      this.downloading.set('');
    }
  }
  async print(ticket: TicketView): Promise<void> {
    this.printing.set(ticket.orderId);
    await document.fonts.ready;
    requestAnimationFrame(() => {
      window.print();
      this.printing.set('');
    });
  }
}
