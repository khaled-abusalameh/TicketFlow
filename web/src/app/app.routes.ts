import { Routes } from '@angular/router';
import { signedIn, organizerOnly } from './core/auth-guard';
export const routes: Routes = [
  {
    path: 'event-cancellations',
    canActivate: [signedIn],
    loadComponent: () => import('./pages/event-cancellations').then((m) => m.EventCancellations),
    title: 'Event cancellation — TicketFlow',
  },
  {
    path: 'gate',
    canActivate: [signedIn],
    loadComponent: () => import('./pages/gate').then((m) => m.Gate),
    title: 'Ticket admission — TicketFlow',
  },
  {
    path: 'management',
    canActivate: [signedIn],
    loadComponent: () => import('./pages/management').then((m) => m.Management),
    title: 'Venues and access — TicketFlow',
  },
  {
    path: '',
    loadComponent: () => import('./pages/discover').then((m) => m.Discover),
    title: 'Find your next night — TicketFlow',
  },
  {
    path: 'events/:id',
    loadComponent: () => import('./pages/event').then((m) => m.EventPage),
    title: 'Choose your seat — TicketFlow',
  },
  {
    path: 'checkout/:id',
    canActivate: [signedIn],
    loadComponent: () => import('./pages/checkout').then((m) => m.Checkout),
    title: 'Checkout — TicketFlow',
  },
  {
    path: 'tickets',
    canActivate: [signedIn],
    loadComponent: () => import('./pages/tickets').then((m) => m.Tickets),
    title: 'My tickets — TicketFlow',
  },
  {
    path: 'bookings',
    canActivate: [signedIn],
    loadComponent: () => import('./pages/bookings').then((m) => m.Bookings),
    title: 'Manage bookings — TicketFlow',
  },
  {
    path: 'bookings/:id',
    canActivate: [signedIn],
    loadComponent: () => import('./pages/bookings').then((m) => m.Bookings),
    title: 'Manage booking — TicketFlow',
  },
  {
    path: 'organizer',
    canActivate: [organizerOnly],
    loadComponent: () => import('./pages/organizer').then((m) => m.Organizer),
    title: 'Your box office — TicketFlow',
  },
  {
    path: 'login',
    loadComponent: () => import('./pages/auth').then((m) => m.AuthPage),
    title: 'Sign in — TicketFlow',
  },
  {
    path: 'register',
    loadComponent: () => import('./pages/auth').then((m) => m.AuthPage),
    title: 'Create account — TicketFlow',
  },
  {
    path: 'styleguide',
    loadComponent: () => import('./pages/styleguide').then((m) => m.Styleguide),
    title: 'The Box Office — TicketFlow',
  },
  {
    path: '**',
    loadComponent: () => import('./pages/not-found').then((m) => m.NotFound),
    title: 'Off the programme — TicketFlow',
  },
];
