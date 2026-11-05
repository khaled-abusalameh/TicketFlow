import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { toSignal } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { Appearance } from '../core/appearance';
import { problem } from '../core/api';
import { ManagementApi } from '../core/management-api';
import {
  HallView,
  VenueView,
  VenueMember,
  ManagedUser,
  ManagementAccess,
  ManagementAudit,
} from '../generated/models';

@Component({
  selector: 'app-management',
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: './management.html',
  styleUrl: './management.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Management {
  readonly ui = inject(Appearance);
  private readonly api = inject(ManagementApi);
  private readonly fb = inject(FormBuilder);
  readonly access = signal<ManagementAccess | null>(null);
  readonly venues = signal<VenueView[]>([]);
  readonly selected = signal<VenueView | null>(null);
  readonly halls = signal<HallView[]>([]);
  readonly members = signal<VenueMember[]>([]);
  readonly users = signal<ManagedUser[]>([]);
  readonly audit = signal<ManagementAudit[]>([]);
  readonly loading = signal(true);
  readonly busy = signal(false);
  readonly error = signal('');
  readonly success = signal('');
  readonly editing = signal<HallView | null>(null);
  readonly selectedHall = signal('');
  private selectionVersion = 0;
  readonly venueForm = this.fb.nonNullable.group({
    name: ['', [Validators.required, Validators.maxLength(100)]],
    address: ['', [Validators.required, Validators.maxLength(300)]],
    active: [true],
  });
  readonly hallForm = this.fb.nonNullable.group({
    name: ['', [Validators.required, Validators.maxLength(50)]],
    rows: [10, [Validators.required, Validators.min(1), Validators.max(26)]],
    columns: [20, [Validators.required, Validators.min(1), Validators.max(40)]],
    tier: ['General', [Validators.required, Validators.maxLength(40)]],
    active: [true],
  });
  readonly hallValues = toSignal(this.hallForm.valueChanges, {
    initialValue: this.hallForm.getRawValue(),
  });
  readonly capacity = computed(
    () => (this.hallValues().rows || 0) * (this.hallValues().columns || 0),
  );
  readonly previewRows = computed(() =>
    Array.from(
      { length: Math.min(4, Math.max(0, Math.floor(this.hallValues().rows || 0))) },
      (_, i) => String.fromCharCode(65 + i),
    ),
  );
  readonly previewColumns = computed(() =>
    Array.from(
      { length: Math.min(8, Math.max(0, Math.floor(this.hallValues().columns || 0))) },
      (_, i) => String(i + 1).padStart(2, '0'),
    ),
  );
  readonly permissionForm = this.fb.nonNullable.group({
    email: ['', [Validators.required, Validators.email]],
    permission: ['Organizer', Validators.required],
  });
  readonly memberForm = this.fb.nonNullable.group({
    email: ['', [Validators.required, Validators.email]],
    permission: ['Organizer', Validators.required],
  });
  readonly eventForm = this.fb.nonNullable.group({
    hallId: ['', Validators.required],
    title: ['', [Validators.required, Validators.maxLength(160)]],
    startsAt: ['', Validators.required],
    endsAt: ['', Validators.required],
    amount: [35, [Validators.required, Validators.min(0), Validators.max(1000000)]],
    currency: ['JOD', Validators.required],
  });
  constructor() {
    void this.load();
  }
  permissionLabel(value: string): string {
    const labels: Record<string, [string, string]> = {
      Inspector: ['Ticket inspector', 'موظف فحص التذاكر'],
      Administrator: ['Administrator', 'مدير النظام'],
      VenueManager: ['Venue manager', 'مدير مسرح'],
      Manager: ['Venue manager', 'مدير المسرح'],
      Organizer: ['Organizer', 'منظّم'],
      Customer: ['Customer', 'زبون'],
    };
    const label = labels[value] || [value, value];
    return this.ui.t(label[0], label[1]);
  }
  async load(): Promise<void> {
    this.loading.set(true);
    this.error.set('');
    try {
      const access = await this.api.managementAccess();
      this.access.set(access);
      this.venues.set(await this.api.listVenues());
      if (access.administrator) await this.loadUsers();
    } catch (e) {
      this.error.set(problem(e, this.ui, 'Venue management'));
    } finally {
      this.loading.set(false);
    }
  }
  async loadUsers(email = ''): Promise<void> {
    try {
      this.users.set(await this.api.managementUsers({ email }));
      this.audit.set(await this.api.managementAudit());
    } catch (e) {
      this.error.set(problem(e, this.ui, 'Account management'));
    }
  }
  async select(venue: VenueView): Promise<void> {
    const version = ++this.selectionVersion;
    this.selected.set(venue);
    this.halls.set([]);
    this.members.set([]);
    this.editing.set(null);
    this.eventForm.controls.hallId.setValue('');
    this.venueForm.reset({ name: venue.name, address: venue.address, active: venue.active });
    this.resetHall();
    this.error.set('');
    try {
      const [halls, members] = await Promise.all([
        this.api.listHalls({ venueId: venue.id }),
        venue.canManage ? this.api.venueMembers({ venueId: venue.id }) : Promise.resolve([]),
      ]);
      if (version !== this.selectionVersion) return;
      this.halls.set(halls);
      this.members.set(members);
    } catch (e) {
      if (version === this.selectionVersion) this.error.set(problem(e, this.ui, 'Venue details'));
    }
  }
  newVenue(): void {
    ++this.selectionVersion;
    this.selected.set(null);
    this.halls.set([]);
    this.members.set([]);
    this.venueForm.reset({ name: '', address: '', active: true });
    this.resetHall();
  }
  resetHall(): void {
    this.editing.set(null);
    this.hallForm.reset({ name: '', rows: 10, columns: 20, tier: 'General', active: true });
  }
  editHall(h: HallView): void {
    this.editing.set(h);
    this.hallForm.reset({
      name: h.name,
      rows: h.rows,
      columns: h.columns,
      tier: h.tier,
      active: h.active,
    });
  }
  private async run(action: () => Promise<void>): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set('');
    this.success.set('');
    try {
      await action();
      this.success.set(this.ui.t('Saved successfully.', 'تم الحفظ بنجاح.'));
    } catch (e) {
      this.error.set(problem(e, this.ui, 'Management'));
      setTimeout(() => document.getElementById('management-error')?.focus());
    } finally {
      this.busy.set(false);
    }
  }
  private invalid(): void {
    this.error.set(
      this.ui.t(
        'Complete the required fields with valid values.',
        'كمّل الحقول المطلوبة بقيم صحيحة.',
      ),
    );
    setTimeout(() => document.getElementById('management-error')?.focus());
  }
  async saveVenue(): Promise<void> {
    this.venueForm.markAllAsTouched();
    if (this.venueForm.invalid) {
      this.invalid();
      return;
    }
    const current = this.selected();
    const value = this.venueForm.getRawValue();
    await this.run(async () => {
      let id = current?.id;
      if (current) await this.api.updateVenue({ venueId: current.id, body: value });
      else
        id = (await this.api.createVenue({ body: { name: value.name, address: value.address } }))
          .id;
      const venues = await this.api.listVenues();
      this.venues.set(venues);
      const selected = venues.find((v) => v.id === id);
      if (selected) await this.select(selected);
    });
  }
  async saveHall(): Promise<void> {
    this.hallForm.markAllAsTouched();
    const value = this.hallForm.getRawValue();
    const venue = this.selected();
    if (
      !venue ||
      this.hallForm.invalid ||
      !Number.isInteger(value.rows) ||
      !Number.isInteger(value.columns)
    ) {
      this.invalid();
      return;
    }
    const edit = this.editing();
    await this.run(async () => {
      if (edit)
        await this.api.updateHall({
          venueId: venue.id,
          hallId: edit.id,
          body: { ...value, revision: edit.revision },
        });
      else await this.api.createHall({ venueId: venue.id, body: { ...value, revision: 0 } });
      this.halls.set(await this.api.listHalls({ venueId: venue.id }));
      this.resetHall();
    });
  }
  async changePermission(): Promise<void> {
    this.permissionForm.markAllAsTouched();
    if (this.permissionForm.invalid) {
      this.invalid();
      return;
    }
    await this.run(async () => {
      await this.api.changePermission({ body: this.permissionForm.getRawValue() });
      await this.loadUsers();
      this.venues.set(await this.api.listVenues());
      this.newVenue();
    });
  }
  async assign(): Promise<void> {
    const venue = this.selected();
    this.memberForm.markAllAsTouched();
    if (!venue || this.memberForm.invalid) {
      this.invalid();
      return;
    }
    await this.run(async () => {
      await this.api.assignVenueMember({ venueId: venue.id, body: this.memberForm.getRawValue() });
      this.members.set(await this.api.venueMembers({ venueId: venue.id }));
      this.memberForm.controls.email.reset();
    });
  }
  async remove(member: VenueMember): Promise<void> {
    const venue = this.selected();
    if (!venue) return;
    await this.run(async () => {
      await this.api.removeVenueMember({ venueId: venue.id, userId: member.userId });
      this.members.set(await this.api.venueMembers({ venueId: venue.id }));
    });
  }
  async createEvent(): Promise<void> {
    this.eventForm.markAllAsTouched();
    const value = this.eventForm.getRawValue();
    const hall = this.halls().find((h) => h.id === value.hallId);
    const start = Date.parse(value.startsAt),
      end = Date.parse(value.endsAt);
    if (
      this.eventForm.invalid ||
      !hall ||
      !Number.isFinite(start) ||
      !Number.isFinite(end) ||
      start <= Date.now() ||
      end <= start
    ) {
      this.invalid();
      return;
    }
    await this.run(async () => {
      await this.api.createManagedEvent({
        body: {
          hallId: hall.id,
          hallRevision: hall.revision,
          title: value.title,
          slug: 'event-' + crypto.randomUUID(),
          startsAt: new Date(start).toISOString(),
          endsAt: new Date(end).toISOString(),
          amount: value.amount,
          currency: value.currency,
        },
      });
      this.eventForm.controls.title.reset();
    });
  }
}
