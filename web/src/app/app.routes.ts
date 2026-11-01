import { Routes } from '@angular/router';
export const routes: Routes = [
  {
    path: 'styleguide',
    loadComponent: () => import('./pages/styleguide').then((m) => m.Styleguide),
    title: 'The Box Office — TicketFlow',
  },
  { path: '', pathMatch: 'full', redirectTo: 'styleguide' },
];
