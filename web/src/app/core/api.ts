import { HttpClient, HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject, Injectable, InjectionToken } from '@angular/core';
import { catchError, firstValueFrom, switchMap, throwError } from 'rxjs';
import { Session } from './session';
import { Appearance } from './appearance';
import {
  BookingReceipt,
  Dashboard,
  EventDetails,
  EventDraft,
  EventPage,
  ExportStatus,
  NotificationView,
  OrderDetails,
  SeatMap,
  TicketView,
} from './contracts';
export const API_ROOT = new InjectionToken<string>('API_ROOT', {
  providedIn: 'root',
  factory: () => '/api/v1',
});
export const apiInterceptor: HttpInterceptorFn = (request, next) => {
  if (!request.url.startsWith('/api/v1/')) return next(request);
  const session = inject(Session);
  const headers: Record<string, string> = { 'X-Correlation-ID': crypto.randomUUID() };
  if (session.token) headers['Authorization'] = 'Bearer ' + session.token;
  const authorized = request.clone({ setHeaders: headers, withCredentials: true });
  return next(authorized).pipe(
    catchError((error) => {
      if (
        error instanceof HttpErrorResponse &&
        error.status === 401 &&
        session.user() &&
        !request.url.includes('/auth/')
      )
        return session
          .refresh()
          .pipe(
            switchMap(() =>
              next(authorized.clone({ setHeaders: { Authorization: 'Bearer ' + session.token } })),
            ),
          );
      return throwError(() => error);
    }),
  );
};
@Injectable({ providedIn: 'root' })
export class Api {
  private readonly http = inject(HttpClient);
  private readonly root = inject(API_ROOT);
  events(q = '', cursor = '') {
    return firstValueFrom(
      this.http.get<EventPage>(this.root + '/events', { params: { q, cursor } }),
    );
  }
  event(id: string) {
    return firstValueFrom(
      this.http.get<EventDetails>(this.root + '/events/' + encodeURIComponent(id)),
    );
  }
  seats(id: string) {
    return firstValueFrom(
      this.http.get<SeatMap>(this.root + '/events/' + encodeURIComponent(id) + '/seats'),
    );
  }
  hold(id: string, seatId: string, key: string) {
    return firstValueFrom(
      this.http.post<BookingReceipt>(
        this.root + '/events/' + encodeURIComponent(id) + '/holds',
        { seatId },
        { headers: { 'Idempotency-Key': key } },
      ),
    );
  }
  order(id: string) {
    return firstValueFrom(
      this.http.get<OrderDetails>(this.root + '/orders/' + encodeURIComponent(id) + '/details'),
    );
  }
  pay(id: string, key: string) {
    return firstValueFrom(
      this.http.post<BookingReceipt>(
        this.root + '/orders/' + encodeURIComponent(id) + '/payment',
        {},
        { headers: { 'Idempotency-Key': key } },
      ),
    );
  }
  validateTicket(code: string) {
    return firstValueFrom(
      this.http.post<TicketView>(this.root + '/organizer/tickets/validate', { code }),
    );
  }
  tickets() {
    return firstValueFrom(this.http.get<TicketView[]>(this.root + '/tickets'));
  }
  notifications() {
    return firstValueFrom(this.http.get<NotificationView[]>(this.root + '/notifications'));
  }
  dashboard() {
    return firstValueFrom(this.http.get<Dashboard>(this.root + '/organizer/dashboard'));
  }
  createEvent(draft: EventDraft) {
    return firstValueFrom(this.http.post<EventDetails>(this.root + '/organizer/events', draft));
  }
  publish(id: string) {
    return firstValueFrom(
      this.http.post<EventDetails>(
        this.root + '/organizer/events/' + encodeURIComponent(id) + '/publish',
        {},
      ),
    );
  }
  export(fromUtc: string, untilUtc: string) {
    return firstValueFrom(
      this.http.post<ExportStatus>(this.root + '/reports', { fromUtc, untilUtc }),
    );
  }
  exportStatus(id: string) {
    return firstValueFrom(
      this.http.get<ExportStatus>(this.root + '/reports/' + encodeURIComponent(id)),
    );
  }
  time() {
    return firstValueFrom(this.http.get<{ utcNow: string }>(this.root + '/system/time'));
  }
  async download(path: string, name: string): Promise<void> {
    const blob = await firstValueFrom(this.http.get(this.root + path, { responseType: 'blob' }));
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = name;
    link.click();
    setTimeout(() => URL.revokeObjectURL(url), 30000);
  }
}
export function problem(error: unknown, ui: Appearance, context = 'Request'): string {
  if (error instanceof HttpErrorResponse) {
    if (error.status === 401 && context === 'Sign in')
      return ui.t(
        'The email or password did not match. Please try again.',
        'البريد أو كلمة المرور مش صحيحين. جرّب كمان مرة.',
      );
    if (error.status === 401)
      return ui.t(
        'Your session ended. Sign in again to continue.',
        'انتهت جلستك. سجّل دخولك مرة ثانية لتكمّل.',
      );
    if (error.status === 429)
      return ui.t(
        'Too many attempts. Wait a minute, then try again.',
        'محاولات كثيرة. استنّى دقيقة وجرّب كمان مرة.',
      );
    if (error.status === 409)
      return ui.t(
        error.error?.title || 'This seat is no longer available. Choose another seat.',
        String(error.error?.code || '').startsWith('auth.')
          ? 'هذا البريد مستخدم. جرّب تسجيل الدخول.'
          : String(error.error?.code || '').startsWith('event.')
            ? 'تعذّر حفظ الفعالية بهالبيانات. راجعها وحاول مرة ثانية.'
            : 'المقعد ما عاد متاح أو انتهت مهلة الحجز. اختار مقعد ثاني.',
      );
    if (error.status === 0 || error.status >= 500)
      return ui.t(
        context + ' is temporarily unavailable. Please retry.',
        'الخدمة مش متاحة حالياً. جرّب كمان مرة.',
      );
    if (error.status === 404)
      return ui.t('This item is no longer available.', 'هذا العنصر مش متاح.');
    if (typeof error.error?.title === 'string')
      return ui.t(error.error.title, 'تأكد من البيانات وحاول مرة ثانية.');
  }
  return ui.t(
    context + ' could not be completed. Please retry.',
    'تعذّر إكمال الطلب. جرّب كمان مرة.',
  );
}
