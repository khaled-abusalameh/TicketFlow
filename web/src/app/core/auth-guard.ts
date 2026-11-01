import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { Session } from './session';
export const signedIn: CanActivateFn = async (_route, state) => {
  const session = inject(Session),
    router = inject(Router);
  return (
    (await session.ensure()) ||
    router.createUrlTree(['/login'], { queryParams: { returnUrl: state.url } })
  );
};
export const organizerOnly: CanActivateFn = async (_route, state) => {
  const session = inject(Session),
    router = inject(Router);
  if (!(await session.ensure()))
    return router.createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
  return session.user()?.role === 'Organizer' || router.createUrlTree(['/tickets']);
};
export function safeReturnUrl(value: string | null): string {
  return value &&
    /^\/(?:events\/[\w-]+|checkout\/[\w-]+|tickets|organizer)(?:\?seat=[\w-]+)?$/.test(value)
    ? value
    : '/tickets';
}
