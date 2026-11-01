import { TestBed } from '@angular/core/testing';
import { provideHttpClient, withInterceptors, HttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { firstValueFrom } from 'rxjs';
import { Session } from './session';
import { apiInterceptor } from './api';
describe('Rotating browser session', () => {
  let session: Session, http: HttpClient, mock: HttpTestingController;
  const response = (token: string) => ({
    accessToken: token,
    expiresAt: new Date(Date.now() + 300000).toISOString(),
    user: { id: 'user-1', displayName: 'Lina', role: 'Customer' },
  });
  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([apiInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    session = TestBed.inject(Session);
    http = TestBed.inject(HttpClient);
    mock = TestBed.inject(HttpTestingController);
  });
  afterEach(() => mock.verify());
  async function login() {
    const task = session.authenticate('login', {
      email: 'lina@example.test',
      password: 'a-long-test-passphrase',
    });
    mock.expectOne('/api/v1/auth/login').flush(response('old-token'));
    await task;
  }
  it('shares one refresh across concurrent 401s and retries each original request once', async () => {
    await login();
    const tasks = [
      firstValueFrom(http.get('/api/v1/tickets')),
      firstValueFrom(http.get('/api/v1/notifications')),
    ];
    const originals = mock.match(
      (r) => r.url === '/api/v1/tickets' || r.url === '/api/v1/notifications',
    );
    expect(originals).toHaveLength(2);
    for (const request of originals) {
      expect(request.request.headers.get('Authorization')).toBe('Bearer old-token');
      request.flush({}, { status: 401, statusText: 'Unauthorized' });
    }
    const refresh = mock.expectOne('/api/v1/auth/refresh');
    expect(refresh.request.headers.get('X-TicketFlow-Request')).toBe('1');
    expect(refresh.request.withCredentials).toBe(true);
    refresh.flush(response('rotated-token'));
    const retries = mock.match(
      (r) => r.url === '/api/v1/tickets' || r.url === '/api/v1/notifications',
    );
    expect(retries).toHaveLength(2);
    for (const request of retries) {
      expect(request.request.headers.get('Authorization')).toBe('Bearer rotated-token');
      request.flush([]);
    }
    expect(await Promise.all(tasks)).toEqual([[], []]);
  });
  it('clears the session after refresh reuse rejection without a retry loop', async () => {
    await login();
    const settled = Promise.allSettled([
      firstValueFrom(http.get('/api/v1/tickets')),
      firstValueFrom(http.get('/api/v1/notifications')),
    ]);
    for (const request of mock.match((r) => !r.url.includes('/auth/')))
      request.flush({}, { status: 401, statusText: 'Unauthorized' });
    mock
      .expectOne('/api/v1/auth/refresh')
      .flush({ code: 'auth.refresh_reused' }, { status: 401, statusText: 'Unauthorized' });
    expect((await settled).every((result) => result.status === 'rejected')).toBe(true);
    expect(session.user()).toBeNull();
    expect(session.token).toBe('');
  });
  it('settles an in-flight refresh before login can establish a new cookie and session', async () => {
    const restore = firstValueFrom(session.refresh()).catch(() => undefined);
    const signingIn = session.authenticate('login', {
      email: 'lina@example.test',
      password: 'a-long-test-passphrase',
    });
    mock.expectNone('/api/v1/auth/login');
    mock.expectOne('/api/v1/auth/refresh').flush({}, { status: 401, statusText: 'Unauthorized' });
    await restore;
    await Promise.resolve();
    mock.expectOne('/api/v1/auth/login').flush(response('new-session'));
    await signingIn;
    expect(session.token).toBe('new-session');
    expect(session.user()?.displayName).toBe('Lina');
  });
});
