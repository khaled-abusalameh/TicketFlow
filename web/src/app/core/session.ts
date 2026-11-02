import { HttpBackend, HttpClient } from '@angular/common/http';
import { inject, Injectable, signal } from '@angular/core';
import {
  catchError,
  finalize,
  firstValueFrom,
  map,
  Observable,
  shareReplay,
  tap,
  throwError,
} from 'rxjs';
import { AuthResponse, UserInfo } from './contracts';
import { LoginRequest, RegisterRequest } from '../generated/models';
import { login } from '../generated/fn/authentication/login';
import { register } from '../generated/fn/authentication/register';
import { refresh } from '../generated/fn/authentication/refresh';
import { logout } from '../generated/fn/authentication/logout';
@Injectable({ providedIn: 'root' })
export class Session {
  private readonly backend = inject(HttpBackend);
  // Bypass the access-token/refresh interceptor to avoid recursive refresh calls.
  private readonly http = new HttpClient({
    handle: (request) => this.backend.handle(request.clone({ withCredentials: true })),
  });
  readonly user = signal<UserInfo | null>(null);
  private tokenValue = '';
  private expiresAt = 0;
  private restored = false;
  private refreshing?: Observable<AuthResponse>;
  private generation = 0;
  get token(): string {
    return this.tokenValue;
  }
  async ensure(): Promise<boolean> {
    if (this.user()) return true;
    if (this.restored) return false;
    try {
      await firstValueFrom(this.refresh());
      return true;
    } catch {
      return false;
    }
  }
  async accessToken(): Promise<string> {
    if (this.user() && Date.now() > this.expiresAt - 15000) await firstValueFrom(this.refresh());
    return this.tokenValue;
  }
  refresh(): Observable<AuthResponse> {
    if (!this.refreshing) {
      const generation = this.generation;
      this.refreshing = refresh(this.http, '', { 'X-TicketFlow-Request': '1' }).pipe(
        map((response) => response.body),
        tap((value) => {
          if (generation === this.generation) this.accept(value);
        }),
        catchError((error) => {
          if (generation === this.generation) this.clear();
          return throwError(() => error);
        }),
        finalize(() => {
          this.refreshing = undefined;
          this.restored = true;
        }),
        shareReplay({ bufferSize: 1, refCount: false }),
      );
    }
    return this.refreshing;
  }
  async authenticate(
    mode: 'login' | 'register',
    body: LoginRequest & Partial<RegisterRequest>,
  ): Promise<void> {
    // Finish the old refresh response before login can set a new HttpOnly cookie.
    if (this.refreshing) await firstValueFrom(this.refreshing).catch(() => undefined);
    const result =
      mode === 'register'
        ? register(this.http, '', { body: { ...body, displayName: body.displayName ?? '' } })
        : login(this.http, '', { body });
    const response = await firstValueFrom(result.pipe(map((response) => response.body)));
    this.generation++;
    this.accept(response);
  }
  async logout(): Promise<void> {
    await firstValueFrom(logout(this.http, '', { 'X-TicketFlow-Request': '1' }));
    this.clear();
  }
  private accept(value: AuthResponse): void {
    this.user.set(value.user);
    this.tokenValue = value.accessToken;
    this.expiresAt = Date.parse(value.expiresAt);
    this.restored = true;
  }
  private clear(): void {
    this.generation++;
    this.user.set(null);
    this.tokenValue = '';
    this.expiresAt = 0;
    this.restored = true;
  }
}
