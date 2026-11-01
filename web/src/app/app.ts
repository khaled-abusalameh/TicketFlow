import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  inject,
  signal,
} from '@angular/core';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Session } from './core/session';
import { problem } from './core/api';
import { Appearance } from './core/appearance';
import { Icon } from './shared/icon';
@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, Icon],
  templateUrl: './app.html',
  styleUrl: './app.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class App {
  readonly ui = inject(Appearance);
  readonly session = inject(Session);
  readonly signingOut = signal(false);
  readonly sessionError = signal('');
  private readonly router = inject(Router);
  constructor() {
    const destroy = inject(DestroyRef);
    afterNextRender(() => {
      void this.session.ensure();
      let initialNavigationPending = !this.router.navigated;
      this.router.events.pipe(takeUntilDestroyed(destroy)).subscribe((event) => {
        if (event instanceof NavigationEnd) {
          if (initialNavigationPending) {
            initialNavigationPending = false;
            return;
          }
          requestAnimationFrame(() => {
            const target =
              document.querySelector<HTMLElement>('main h1') ||
              document.querySelector<HTMLElement>('main');
            target?.setAttribute('tabindex', '-1');
            target?.focus({ preventScroll: true });
          });
        }
      });
    });
  }
  async signOut(): Promise<void> {
    this.signingOut.set(true);
    this.sessionError.set('');
    try {
      await this.session.logout();
      await this.router.navigateByUrl('/');
    } catch (error) {
      this.sessionError.set(problem(error, this.ui, 'Sign out'));
    } finally {
      this.signingOut.set(false);
    }
  }
}
