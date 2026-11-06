import { inject, Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { firstValueFrom, map } from 'rxjs';
import { API_ROOT } from './api';
import { cancellableEvents } from '../generated/fn/event-cancellations/cancellable-events';
import { eventCancellation } from '../generated/fn/event-cancellations/event-cancellation';
import { cancelEvent } from '../generated/fn/event-cancellations/cancel-event';
@Injectable({ providedIn: 'root' })
export class EventCancellationApi {
  private readonly http = inject(HttpClient);
  private readonly origin = inject(API_ROOT).replace(/\/api\/v1\/?$/, '');
  list() {
    return firstValueFrom(cancellableEvents(this.http, this.origin).pipe(map((r) => r.body)));
  }
  get(eventId: string, offset = 0) {
    return firstValueFrom(
      eventCancellation(this.http, this.origin, { eventId, offset }).pipe(map((r) => r.body)),
    );
  }
  cancel(eventId: string, reason: string, key: string) {
    return firstValueFrom(
      cancelEvent(this.http, this.origin, {
        eventId,
        body: { reason },
        'Idempotency-Key': key,
      }).pipe(map((r) => r.body)),
    );
  }
}
