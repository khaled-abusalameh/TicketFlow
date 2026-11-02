import { TestBed } from '@angular/core/testing';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Api, API_ROOT, apiInterceptor } from './api';
describe('Generated contract adapter', () => {
  it('retains idempotency and cookie/interceptor behavior for generated booking calls', async () => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([apiInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    const http = TestBed.inject(HttpTestingController);
    const pending = TestBed.inject(Api).hold('event-id', 'seat-id', 'same-intent-uuid');
    const request = http.expectOne('/api/v1/events/event-id/holds');
    expect(request.request.method).toBe('POST');
    expect(request.request.body).toEqual({ seatId: 'seat-id' });
    expect(request.request.headers.get('Idempotency-Key')).toBe('same-intent-uuid');
    expect(request.request.headers.has('X-Correlation-ID')).toBe(true);
    expect(request.request.withCredentials).toBe(true);
    const receipt = { orderId: 'order-id', amount: 35, currency: 'JOD' };
    request.flush(receipt, { status: 201, statusText: 'Created' });
    expect(await pending).toEqual(receipt);
    http.verify();
  });
  it('uses the configured SSR origin without duplicating the versioned path', async () => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: API_ROOT, useValue: 'http://api.internal:8080/api/v1' },
      ],
    });
    const http = TestBed.inject(HttpTestingController);
    const pending = TestBed.inject(Api).event('event-id');
    http.expectOne('http://api.internal:8080/api/v1/events/event-id').flush({ id: 'event-id' });
    expect((await pending).id).toBe('event-id');
    http.verify();
  });
});
