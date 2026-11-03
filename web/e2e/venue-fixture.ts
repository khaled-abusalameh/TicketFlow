import { APIRequestContext, expect } from '@playwright/test';
import { execFileSync } from 'node:child_process';
import { resolve } from 'node:path';
import { existsSync } from 'node:fs';

export async function approveFixture(
  request: APIRequestContext,
  id: string,
  email: string,
  password: string,
) {
  if (!/^[0-9a-f-]{36}$/i.test(id)) throw new Error('Invalid fixture identity');
  execFileSync(
    'pwsh',
    [
      '-NoProfile',
      '-File',
      existsSync(resolve('scripts/provision-browser-fixture.ps1'))
        ? resolve('scripts/provision-browser-fixture.ps1')
        : resolve('../scripts/provision-browser-fixture.ps1'),
      '-UserId',
      id,
      ...(process.env['TICKETFLOW_COMPOSE'] ? ['-Compose'] : []),
    ],
    { stdio: 'pipe' },
  );
  const login = await request.post('/api/v1/auth/login', { data: { email, password } });
  expect(login.status()).toBe(200);
  return login.json();
}

export async function createHallEvent(
  request: APIRequestContext,
  headers: Record<string, string>,
  slug: string,
  title: string,
  rows: number,
  columns: number,
) {
  const venueResponse = await request.post('/api/v1/management/venues', {
    headers,
    data: { name: 'Fixture theatre', address: 'Amman' },
  });
  expect(venueResponse.status()).toBe(200);
  const venue = await venueResponse.json();
  const hallResponse = await request.post(`/api/v1/management/venues/${venue.id}/halls`, {
    headers,
    data: { name: 'Main hall', rows, columns, tier: 'Stalls', revision: 0 },
  });
  expect(hallResponse.status()).toBe(200);
  const hall = await hallResponse.json();
  return request.post('/api/v1/management/events', {
    headers,
    data: {
      hallId: hall.id,
      hallRevision: hall.revision,
      slug,
      title,
      startsAt: new Date(Date.now() + 14 * 86400000).toISOString(),
      endsAt: new Date(Date.now() + 14 * 86400000 + 7200000).toISOString(),
      amount: 35,
      currency: 'JOD',
    },
  });
}
