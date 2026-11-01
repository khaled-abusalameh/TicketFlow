import { HttpBackend, HttpClient } from '@angular/common/http';
import { inject, Injectable, signal } from '@angular/core';
import {
  catchError,
  finalize,
  firstValueFrom,
  Observable,
  shareReplay,
  tap,
  throwError,
} from 'rxjs';
import { AuthResponse, UserInfo } from './contracts';
@Injectable({ providedIn: 'root' })
export class Session {
  private readonly http = new HttpClient(inject(HttpBackend));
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
      this.refreshing = this.http
        .post<AuthResponse>(
          '/api/v1/auth/refresh',
          {},
          { headers: { 'X-TicketFlow-Request': '1' }, withCredentials: true },
        )
        .pipe(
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
  async authenticate(mode: 'login' | 'register', body: object): Promise<void> {
    // Finish the old refresh response before login can set a new HttpOnly cookie.
    if (this.refreshing) await firstValueFrom(this.refreshing).catch(() => undefined);
    const response = await firstValueFrom(
      this.http.post<AuthResponse>('/api/v1/auth/' + mode, body, { withCredentials: true }),
    );
    this.generation++;
    this.accept(response);
  }
  async logout(): Promise<void> {
    await firstValueFrom(
      this.http.post(
        '/api/v1/auth/logout',
        {},
        { headers: { 'X-TicketFlow-Request': '1' }, withCredentials: true },
      ),
    );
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
