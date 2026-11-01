import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Appearance } from '../core/appearance';
import { Session } from '../core/session';
import { problem } from '../core/api';
import { safeReturnUrl } from '../core/auth-guard';
import { Icon } from '../shared/icon';
@Component({
  selector: 'app-auth',
  imports: [ReactiveFormsModule, RouterLink, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './auth.html',
  styleUrl: './auth.css',
})
export class AuthPage {
  readonly ui = inject(Appearance);
  readonly session = inject(Session);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  readonly register = this.route.snapshot.routeConfig?.path === 'register';
  readonly busy = signal(false);
  readonly error = signal('');
  readonly submitted = signal(false);
  readonly visible = signal(false);
  readonly form = inject(FormBuilder).nonNullable.group({
    displayName: ['', this.register ? [Validators.required, Validators.maxLength(80)] : []],
    email: ['', [Validators.required, Validators.email, Validators.maxLength(254)]],
    password: [
      '',
      [
        Validators.required,
        Validators.maxLength(128),
        ...(this.register ? [Validators.minLength(12)] : []),
      ],
    ],
    organizer: [false],
  });
  readonly returnUrl = safeReturnUrl(this.route.snapshot.queryParamMap.get('returnUrl'));
  invalid(name: 'displayName' | 'email' | 'password'): boolean {
    return (
      this.form.controls[name].invalid && (this.submitted() || this.form.controls[name].touched)
    );
  }
  async submit(): Promise<void> {
    if (this.busy()) return;
    this.submitted.set(true);
    this.error.set('');
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      setTimeout(() => document.getElementById('auth-errors')?.focus());
      return;
    }
    this.busy.set(true);
    try {
      await this.session.authenticate(
        this.register ? 'register' : 'login',
        this.form.getRawValue(),
      );
      await this.router.navigateByUrl(this.returnUrl);
    } catch (error) {
      this.error.set(problem(error, this.ui, this.register ? 'Registration' : 'Sign in'));
      setTimeout(() => document.getElementById('auth-errors')?.focus());
    } finally {
      this.busy.set(false);
    }
  }
}
