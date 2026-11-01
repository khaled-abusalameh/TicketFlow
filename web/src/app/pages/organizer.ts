import {
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  inject,
  signal,
} from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { toSignal } from '@angular/core/rxjs-interop';
import { Api, problem } from '../core/api';
import { Appearance } from '../core/appearance';
import { Dashboard, ExportStatus, TicketView } from '../core/contracts';
import { Session } from '../core/session';
import { Icon } from '../shared/icon';
import { SalesChart } from '../shared/sales-chart';
@Component({
  selector: 'app-organizer',
  imports: [ReactiveFormsModule, RouterLink, Icon, SalesChart],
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
  readonly form = inject(FormBuilder).nonNullable.group({
    title: ['', [Validators.required, Validators.maxLength(160)]],
    venue: ['', [Validators.required, Validators.maxLength(160)]],
    startsAt: [
      new Date(Date.now() + 21 * 86400000).toISOString().slice(0, 10) + 'T20:00',
      Validators.required,
    ],
    rows: [25, [Validators.required, Validators.min(1), Validators.max(26)]],
    columns: [20, [Validators.required, Validators.min(1), Validators.max(40)]],
    tier: ['General', [Validators.required, Validators.maxLength(40)]],
    amount: [35, [Validators.required, Validators.min(0), Validators.max(1000000)]],
    currency: ['JOD', Validators.required],
  });
  readonly values = toSignal(this.form.valueChanges, { initialValue: this.form.getRawValue() });
  readonly capacity = computed(() => (this.values().rows || 0) * (this.values().columns || 0));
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
  async create(): Promise<void> {
    if (this.creating()) return;
    this.form.markAllAsTouched();
    this.createError.set('');
    this.created.set('');
    const value = this.form.getRawValue();
    const digits = value.currency === 'JOD' ? 3 : 2;
    const precision = Math.abs(
      value.amount * 10 ** digits - Math.round(value.amount * 10 ** digits),
    );
    if (
      this.form.invalid ||
      !Number.isInteger(value.rows) ||
      !Number.isInteger(value.columns) ||
      !Number.isFinite(Date.parse(value.startsAt)) ||
      Date.parse(value.startsAt) <= Date.now() ||
      precision > 0.000001
    ) {
      this.createError.set(
        this.ui.t(
          'Complete every field. Use a future date, whole row/seat counts, and up to 3 decimals for JOD or 2 for USD/EUR.',
          'كمّل كل الحقول. اختار موعد جاي، وعدد صفوف ومقاعد صحيح، و٣ خانات للدينار أو خانتين للدولار واليورو.',
        ),
      );
      setTimeout(() => document.getElementById('create-error')?.focus());
      return;
    }
    this.creating.set(true);
    try {
      const seats = Array.from({ length: value.rows }, (_, r) =>
        Array.from({ length: value.columns }, (_, c) => ({
          label: String.fromCharCode(65 + r) + (c + 1).toString().padStart(2, '0'),
          tier: value.tier,
          amount: value.amount,
          currency: value.currency,
        })),
      ).flat();
      await this.api.createEvent({
        title: value.title,
        venue: value.venue,
        startsAt: new Date(value.startsAt).toISOString(),
        slug:
          (value.title
            .toLowerCase()
            .replace(/[^a-z0-9]+/g, '-')
            .replace(/^-|-$/g, '')
            .slice(0, 80) || 'event') +
          '-' +
          crypto.randomUUID().slice(0, 8),
        seats,
      });
      this.created.set(
        this.ui.t(
          'Draft created. Review it below, then publish when you’re ready.',
          'تم إنشاء المسودة. راجعها تحت، وانشرها لما تكون جاهز.',
        ),
      );
      this.form.controls.title.reset();
      await this.load();
    } catch (error) {
      this.createError.set(problem(error, this.ui, 'Draft creation'));
    } finally {
      this.creating.set(false);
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
      await this.api.download('/reports/' + report.id + '/download', 'ticketflow-revenue.csv');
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
