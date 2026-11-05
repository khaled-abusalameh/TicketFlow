import {
  ChangeDetectionStrategy,
  Component,
  computed,
  ElementRef,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { Appearance } from '../core/appearance';
import { Seat } from '../core/contracts';
import { Icon } from './icon';
export function seatRows(seats: Seat[]): { name: string; seats: Seat[] }[] {
  const groups = new Map<string, Seat[]>();
  for (const seat of seats) {
    const row = /^([A-Za-z]+)[- ]?\d+$/.exec(seat.label)?.[1] || '—';
    groups.set(row, [...(groups.get(row) || []), seat]);
  }
  return [...groups]
    .sort((a, b) => a[0].localeCompare(b[0], undefined, { numeric: true }))
    .map(([name, items]) => ({
      name,
      seats: items.sort((a, b) => a.label.localeCompare(b.label, undefined, { numeric: true })),
    }));
}
@Component({
  selector: 'app-seat-map',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './seat-map.html',
  styleUrl: './seat-map.css',
})
export class SeatMapComponent {
  readonly ui = inject(Appearance);
  private readonly element = inject<ElementRef<HTMLElement>>(ElementRef);
  readonly seats = input.required<Seat[]>();
  readonly selected = input('');
  readonly selectedIds = input<string[]>([]);
  readonly disabled = input(false);
  isSelected(id: string): boolean {
    return this.selectedIds().includes(id) || this.selected() === id;
  }
  readonly choose = output<string>();
  readonly zoom = signal(1);
  readonly tier = signal('');
  readonly focused = signal('');
  readonly pickerRow = signal('');
  readonly tiers = computed(() => [...new Set(this.seats().map((s) => s.tier))]);
  readonly rows = computed(() =>
    seatRows(this.seats().filter((s) => !this.tier() || s.tier === this.tier())),
  );
  readonly currentRow = computed(
    () => this.rows().find((r) => r.name === this.pickerRow()) || this.rows()[0],
  );
  readonly columns = computed(() => Math.max(1, ...this.rows().map((r) => r.seats.length)));
  label(seat: Seat): string {
    return (
      seat.label +
      ', ' +
      seat.tier +
      ', ' +
      this.ui.money(seat.amount, seat.currency) +
      ', ' +
      this.status(seat)
    );
  }
  status(seat: Seat): string {
    return this.isSelected(seat.id) && seat.status === 'Available'
      ? this.ui.t('Selected', 'اختيارك')
      : seat.status === 'Sold'
        ? this.ui.t('Sold', 'مباع')
        : seat.status === 'Held'
          ? this.ui.t('Held by another customer', 'محجوز لزبون آخر')
          : this.ui.t('Available', 'متاح');
  }
  pick(id: string): void {
    if (!this.disabled() && this.seats().find((s) => s.id === id)?.status === 'Available')
      this.choose.emit(id);
  }
  changeTier(event: Event): void {
    this.tier.set((event.target as HTMLSelectElement).value);
    this.focused.set('');
    this.pickerRow.set('');
  }
  changeRow(event: Event): void {
    this.pickerRow.set((event.target as HTMLSelectElement).value);
  }
  picker(event: Event): void {
    this.pick((event.target as HTMLSelectElement).value);
    (event.target as HTMLSelectElement).value = '';
  }
  tabIndex(seat: Seat): number {
    return (this.focused() || this.rows()[0]?.seats[0]?.id) === seat.id ? 0 : -1;
  }
  move(event: KeyboardEvent, row: number, col: number): void {
    let r = row,
      c = col;
    const rows = this.rows();
    switch (event.key) {
      case 'ArrowLeft':
        c--;
        break;
      case 'ArrowRight':
        c++;
        break;
      case 'ArrowUp':
        r--;
        break;
      case 'ArrowDown':
        r++;
        break;
      case 'Home':
        if (event.ctrlKey) r = 0;
        c = 0;
        break;
      case 'End':
        if (event.ctrlKey) r = rows.length - 1;
        c = rows[r].seats.length - 1;
        break;
      default:
        return;
    }
    event.preventDefault();
    r = Math.max(0, Math.min(rows.length - 1, r));
    c = Math.max(0, Math.min(rows[r].seats.length - 1, c));
    const id = rows[r].seats[c].id;
    this.focused.set(id);
    const target = this.element.nativeElement.querySelector<HTMLButtonElement>(
      '[data-seat-id="' + id + '"]',
    );
    target?.focus({ preventScroll: true });
    target?.scrollIntoView({ block: 'nearest', inline: 'nearest' });
  }
}
