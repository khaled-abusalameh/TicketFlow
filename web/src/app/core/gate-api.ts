import { inject, Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { firstValueFrom, map } from 'rxjs';
import { API_ROOT } from './api';
import { gateEvents } from '../generated/fn/admission/gate-events';
import { inspectAdmission } from '../generated/fn/admission/inspect-admission';
import { admitTicket } from '../generated/fn/admission/admit-ticket';
import { admissionHistory } from '../generated/fn/admission/admission-history';
import { GateRequest } from '../generated/models';
@Injectable({ providedIn: 'root' })
export class GateApi {
  private readonly http = inject(HttpClient);
  private readonly origin = inject(API_ROOT).replace(/\/api\/v1\/?$/, '');
  events() {
    return firstValueFrom(gateEvents(this.http, this.origin).pipe(map((r) => r.body)));
  }
  inspect(body: GateRequest) {
    return firstValueFrom(
      inspectAdmission(this.http, this.origin, { body }).pipe(map((r) => r.body)),
    );
  }
  admit(body: GateRequest, key: string) {
    return firstValueFrom(
      admitTicket(this.http, this.origin, { body, 'Idempotency-Key': key }).pipe(
        map((r) => r.body),
      ),
    );
  }
  history(eventId: string) {
    return firstValueFrom(
      admissionHistory(this.http, this.origin, { eventId }).pipe(map((r) => r.body)),
    );
  }
}
