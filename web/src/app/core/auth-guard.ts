import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { Session } from './session';
import { ManagementApi } from './management-api';
export const signedIn: CanActivateFn = async (_route, state) => {
  const session = inject(Session),
    router = inject(Router);
  return (
    (await session.ensure()) ||
    router.createUrlTree(['/login'], { queryParams: { returnUrl: state.url } })
  );
};
export const organizerOnly: CanActivateFn = async (_route, state) => {
  const management = inject(ManagementApi);
  const session = inject(Session),
    router = inject(Router);
  if (!(await session.ensure()))
    return router.createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
  if (session.user()?.role === 'Organizer') return true;
  try {
    if ((await management.managementAccess()).organizer) return true;
  } catch {
    /* Server authorization remains authoritative. */
  }
  return router.createUrlTree(['/tickets']);
};
export function safeReturnUrl(value: string | null): string {
  return value &&
    /^\/(?:events\/[\w-]+|checkout\/[\w-]+|tickets|organizer|management|gate|bookings(?:\/[\w-]+)?)(?:\?seats?=[\w-]+(?:,[\w-]+){0,9})?$/.test(
      value,
    )
    ? value
    : '/tickets';
}
