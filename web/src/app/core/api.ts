import { downloadSeatTicket } from '../generated/fn/account/download-seat-ticket';
import { HttpClient, HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject, Injectable, InjectionToken } from '@angular/core';
import { catchError, firstValueFrom, map, Observable, switchMap, throwError } from 'rxjs';
import { Session } from './session';
import { Appearance } from './appearance';
import { EventDraft } from './contracts';
import { StrictHttpResponse } from '../generated/strict-http-response';
import { listEvents } from '../generated/fn/events/list-events';
import { getEvent } from '../generated/fn/events/get-event';
import { getSeats } from '../generated/fn/events/get-seats';
import { holdSeat } from '../generated/fn/events/hold-seat';
import { holdSeats } from '../generated/fn/events/hold-seats';
import { payOrder } from '../generated/fn/orders/pay-order';
import { getOrderDetails } from '../generated/fn/account/get-order-details';
import { listTickets } from '../generated/fn/account/list-tickets';
import { listNotifications } from '../generated/fn/account/list-notifications';
import { getDashboard } from '../generated/fn/account/get-dashboard';
import { validateTicket } from '../generated/fn/account/validate-ticket';
import { downloadTicket } from '../generated/fn/account/download-ticket';
import { createEvent } from '../generated/fn/organizer/create-event';
import { publishEvent } from '../generated/fn/organizer/publish-event';
import { createReport } from '../generated/fn/reports/create-report';
import { getReport } from '../generated/fn/reports/get-report';
import { downloadReport } from '../generated/fn/reports/download-report';
import { getServerTime } from '../generated/fn/ticket-flow-api/get-server-time';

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
  // Generated paths include /api/v1. Preserve the SSR origin override.
  private readonly origin = inject(API_ROOT).replace(/\/api\/v1\/?$/, '');
  private invoke<P, R>(
    operation: (http: HttpClient, origin: string, params: P) => Observable<StrictHttpResponse<R>>,
    params: P,
  ): Promise<R> {
    return firstValueFrom(
      operation(this.http, this.origin, params).pipe(map((response) => response.body)),
    );
  }
  events(q = '', cursor = '') {
    return this.invoke(listEvents, { q, cursor });
  }
  event(id: string) {
    return this.invoke(getEvent, { eventId: id });
  }
  seats(id: string) {
    return this.invoke(getSeats, { eventId: id });
  }
  hold(id: string, seatId: string, key: string) {
    return this.invoke(holdSeat, { eventId: id, body: { seatId }, 'Idempotency-Key': key });
  }
  holdMany(id: string, seatIds: string[], key: string) {
    return seatIds.length === 1
      ? this.hold(id, seatIds[0], key)
      : this.invoke(holdSeats, { eventId: id, body: { seatIds }, 'Idempotency-Key': key });
  }
  order(id: string) {
    return this.invoke(getOrderDetails, { id });
  }
  pay(id: string, key: string) {
    return this.invoke(payOrder, { orderId: id, 'Idempotency-Key': key });
  }
  validateTicket(code: string) {
    return this.invoke(validateTicket, { body: { code } });
  }
  tickets() {
    return this.invoke(listTickets, {});
  }
  notifications() {
    return this.invoke(listNotifications, {});
  }
  dashboard() {
    return this.invoke(getDashboard, {});
  }
  createEvent(draft: EventDraft) {
    return this.invoke(createEvent, { body: draft });
  }
  publish(id: string) {
    return this.invoke(publishEvent, { eventId: id });
  }
  export(fromUtc: string, untilUtc: string) {
    return this.invoke(createReport, { body: { fromUtc, untilUtc } });
  }
  exportStatus(id: string) {
    return this.invoke(getReport, { id });
  }
  time() {
    return this.invoke(getServerTime, {});
  }
  async downloadTicket(id: string, name: string, seatId?: string): Promise<void> {
    this.save(
      seatId
        ? await this.invoke(downloadSeatTicket, { id, seatId })
        : await this.invoke(downloadTicket, { id }),
      name,
    );
  }
  async downloadReport(id: string, name: string): Promise<void> {
    this.save(await this.invoke(downloadReport, { id }), name);
  }
  private save(blob: Blob, name: string): void {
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
    const cancellationMessages: Record<string, [string, string]> = {
      'ticket.upgrade_required': [
        'This old group QR was replaced. Ask for the individual seat ticket from My Tickets.',
        'رمز المجموعة القديم تم استبداله. اطلب تذكرة المقعد المستقلة من صفحة تذاكري.',
      ],
      'cancellation.admitted': [
        'Entry was recorded. This booking cannot be cancelled or refunded.',
        'تم تسجيل الدخول. هذا الحجز ما بنلغى ولا بسترد مبلغه.',
      ],
      'cancellation.forbidden': [
        'Customer cancellation closes when the event starts. Contact an authorized operator.',
        'بدأت الفعالية وانتهت مهلة إلغاء العميل. تواصل مع المنظّم أو مدير المسرح المخوّل.',
      ],
      'cancellation.closed': [
        'This booking is no longer cancellable. Refresh its status.',
        'هذا الحجز ما عاد متاح للإلغاء. حدّث حالته.',
      ],
      'cancellation.conflict': [
        'This request key belongs to another cancellation. Refresh the booking before trying again.',
        'هذا الطلب مرتبط بإلغاء سابق مختلف. حدّث حالة الحجز قبل المحاولة.',
      ],
      'cancellation.validation': [
        'Enter a cancellation reason of 5–300 characters.',
        'اكتب سبب الإلغاء من ٥ إلى ٣٠٠ حرف.',
      ],
    };
    const cancellationMessage = cancellationMessages[String(error.error?.code || '')];
    if (cancellationMessage) return ui.t(...cancellationMessage);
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
