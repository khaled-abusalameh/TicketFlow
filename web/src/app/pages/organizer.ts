import {
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  inject,
  signal,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api, problem } from '../core/api';
import { Appearance } from '../core/appearance';
import { Dashboard, ExportStatus, TicketView } from '../core/contracts';
import { Session } from '../core/session';
import { Icon } from '../shared/icon';
import { SalesChart } from '../shared/sales-chart';
@Component({
  selector: 'app-organizer',
  imports: [RouterLink, Icon, SalesChart],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './organizer.html',
  styleUrl: './organizer.css',
})
export class Organizer {
  readonly ui = inject(Appearance);
  readonly session = inject(Session);
  private readonly api = inject(Api);
  readonly data = signal<Dashboard | null>(null);
  readonly loading = signal(true);
  readonly error = signal('');
  readonly actionError = signal('');
  readonly currency = signal('JOD');
  readonly publishing = signal('');
  readonly exporting = signal(false);
  readonly report = signal<ExportStatus | null>(null);
  readonly creating = signal(false);
  readonly createError = signal('');
  readonly created = signal('');
  readonly checked = signal<TicketView | null>(null);
  readonly checkError = signal('');
  readonly checking = signal(false);
  readonly currencies = computed(() => [
    ...new Set([
      ...(this.data()?.revenue.map((r) => r.currency) || []),
      ...(this.data()?.tiers.map((t) => t.currency) || []),
    ]),
  ]);
  readonly revenue = computed(() =>
    this.data()?.revenue.find((r) => r.currency === this.currency()),
  );
  readonly tiers = computed(
    () => this.data()?.tiers.filter((t) => t.currency === this.currency()) || [],
  );
  readonly sold = computed(() => this.tiers().reduce((sum, t) => sum + t.sold, 0));
  readonly total = computed(() => this.tiers().reduce((sum, t) => sum + t.capacity, 0));
  private disposed = false;
  private reportTimer?: ReturnType<typeof setTimeout>;
  private checks = 0;
  constructor() {
    inject(DestroyRef).onDestroy(() => {
      this.disposed = true;
      clearTimeout(this.reportTimer);
    });
    void this.load();
  }
  async load(): Promise<void> {
    this.loading.set(true);
    this.error.set('');
    try {
      const data = await this.api.dashboard();
      if (this.disposed) return;
      this.data.set(data);
      if (!this.currencies().includes(this.currency()))
        this.currency.set(this.currencies()[0] || 'JOD');
    } catch (error) {
      this.error.set(problem(error, this.ui, 'Your box office'));
    } finally {
      if (!this.disposed) this.loading.set(false);
    }
  }
  changeCurrency(event: Event): void {
    this.currency.set((event.target as HTMLSelectElement).value);
  }
  async publish(id: string): Promise<void> {
    this.publishing.set(id);
    this.actionError.set('');
    try {
      await this.api.publish(id);
      await this.load();
    } catch (error) {
      this.actionError.set(problem(error, this.ui, 'Event publication'));
    } finally {
      this.publishing.set('');
    }
  }
  async export(): Promise<void> {
    if (this.exporting()) return;
    this.actionError.set('');
    this.exporting.set(true);
    try {
      const end = new Date();
      this.report.set(
        await this.api.export(
          new Date(end.getTime() - 30 * 86400000).toISOString(),
          end.toISOString(),
        ),
      );
      this.checks = 0;
      await this.checkReport();
    } catch (error) {
      this.actionError.set(problem(error, this.ui, 'Revenue export'));
      this.exporting.set(false);
    }
  }
  async checkReport(): Promise<void> {
    const report = this.report();
    if (!report || this.disposed) return;
    try {
      const next = await this.api.exportStatus(report.id);
      if (this.disposed) return;
      this.report.set(next);
      if (next.status === 'Queued' && this.checks++ < 20) {
        this.reportTimer = setTimeout(() => void this.checkReport(), 3000);
      } else this.exporting.set(false);
    } catch (error) {
      this.actionError.set(problem(error, this.ui, 'Export status'));
      this.exporting.set(false);
    }
  }
  async downloadReport(): Promise<void> {
    const report = this.report();
    if (!report) return;
    try {
      await this.api.downloadReport(report.id, 'ticketflow-revenue.csv');
    } catch (error) {
      this.actionError.set(problem(error, this.ui, 'Report download'));
    }
  }
  async checkTicket(code: string): Promise<void> {
    if (!code.trim() || this.checking()) return;
    this.checking.set(true);
    this.checkError.set('');
    this.checked.set(null);
    try {
      this.checked.set(await this.api.validateTicket(code.trim()));
    } catch (error) {
      this.checkError.set(problem(error, this.ui, 'Ticket verification'));
    } finally {
      this.checking.set(false);
    }
  }
}
