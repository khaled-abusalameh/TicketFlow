import { inject, Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { firstValueFrom, map } from 'rxjs';
import { API_ROOT } from './api';
import { myBookings } from '../generated/fn/cancellations/my-bookings';
import { managedBooking } from '../generated/fn/cancellations/managed-booking';
import { cancelSeat } from '../generated/fn/cancellations/cancel-seat';
import { cancelBooking } from '../generated/fn/cancellations/cancel-booking';
@Injectable({ providedIn: 'root' })
export class CancellationApi {
  private readonly http = inject(HttpClient);
  private readonly origin = inject(API_ROOT).replace(/\/api\/v1\/?$/, '');
  mine() {
    return firstValueFrom(myBookings(this.http, this.origin).pipe(map((r) => r.body)));
  }
  get(orderId: string) {
    return firstValueFrom(
      managedBooking(this.http, this.origin, { orderId }).pipe(map((r) => r.body)),
    );
  }
  cancel(orderId: string, reason: string, key: string, seatId?: string) {
    if (seatId)
      return firstValueFrom(
        cancelSeat(this.http, this.origin, {
          orderId,
          seatId,
          body: { reason },
          'Idempotency-Key': key,
        }).pipe(map((r) => r.body)),
      );
    return firstValueFrom(
      cancelBooking(this.http, this.origin, {
        orderId,
        body: { reason },
        'Idempotency-Key': key,
      }).pipe(map((r) => r.body)),
    );
  }
}
