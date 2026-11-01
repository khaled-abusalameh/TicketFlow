import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { debounceTime, distinctUntilChanged } from 'rxjs';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Api, problem } from '../core/api';
import { Appearance } from '../core/appearance';
import { EventDetails } from '../core/contracts';
import { Icon } from '../shared/icon';
import { Poster } from '../shared/poster';
@Component({
  selector: 'app-discover',
  imports: [ReactiveFormsModule, RouterLink, Icon, Poster],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './discover.html',
  styleUrl: './discover.css',
})
export class Discover {
  readonly ui = inject(Appearance);
  private readonly api = inject(Api);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  readonly search = new FormControl('', { nonNullable: true });
  readonly events = signal<EventDetails[]>([]);
  readonly loading = signal(true);
  readonly more = signal(false);
  readonly error = signal('');
  readonly cursor = signal<string | null>(null);
  private sequence = 0;
  constructor() {
    const destroy = inject(DestroyRef);
    this.route.queryParamMap.pipe(takeUntilDestroyed(destroy)).subscribe((params) => {
      this.search.setValue(params.get('q') || '', { emitEvent: false });
      void this.load();
    });
    this.search.valueChanges
      .pipe(debounceTime(300), distinctUntilChanged(), takeUntilDestroyed(destroy))
      .subscribe(
        (q) =>
          void this.router.navigate([], {
            relativeTo: this.route,
            queryParams: { q: q || null },
            replaceUrl: true,
          }),
      );
  }
  async load(append = false): Promise<void> {
    const sequence = ++this.sequence;
    this.error.set('');
    if (append) this.more.set(true);
    else this.loading.set(true);
    try {
      const page = await this.api.events(this.search.value, append ? this.cursor() || '' : '');
      if (sequence !== this.sequence) return;
      this.events.set(
        append
          ? [
              ...this.events(),
              ...page.items.filter((x) => !this.events().some((y) => y.id === x.id)),
            ]
          : page.items,
      );
      this.cursor.set(page.nextCursor);
    } catch (error) {
      if (sequence === this.sequence)
        this.error.set(problem(error, this.ui, 'The event programme'));
    } finally {
      if (sequence === this.sequence) {
        this.loading.set(false);
        this.more.set(false);
      }
    }
  }
}
