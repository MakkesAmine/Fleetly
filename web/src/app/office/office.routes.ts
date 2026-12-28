import { Routes } from '@angular/router';
import { adminGuard } from '../core/session';

export default [
  {
    path: '',
    loadComponent: () => import('./office-shell'),
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'today' },
      { path: 'today', loadComponent: () => import('./today') },
      { path: 'calendar', loadComponent: () => import('./calendar/calendar') },
      { path: 'reservations', loadComponent: () => import('./reservations/reservations') },
      { path: 'reservations/new', loadComponent: () => import('./reservations/desk-booking') },
      { path: 'reservations/:id', loadComponent: () => import('./reservations/reservation') },
      { path: 'reservations/:id/contract', loadComponent: () => import('./contract/contract') },
      { path: 'reservations/:id/departure', loadComponent: () => import('./handover/departure') },
      { path: 'reservations/:id/return', loadComponent: () => import('./handover/car-return') },
      { path: 'map', loadComponent: () => import('./map/live-map') },
      { path: 'fleet', loadComponent: () => import('./fleet/fleet') },
      { path: 'fleet/:id', loadComponent: () => import('./fleet/vehicle') },
      { path: 'workshop', loadComponent: () => import('./fleet/workshop') },
      { path: 'customers', loadComponent: () => import('./customers/customers') },
      { path: 'customers/:id', loadComponent: () => import('./customers/customer') },
      { path: 'invoices', loadComponent: () => import('./money/invoices') },
      { path: 'payments', loadComponent: () => import('./money/payments') },
      { path: 'alerts', loadComponent: () => import('./alerts') },
      {
        path: '',
        canActivate: [adminGuard],
        children: [
          { path: 'dashboard', loadComponent: () => import('./money/dashboard') },
          { path: 'prices', loadComponent: () => import('./money/prices') },
          { path: 'expenses', loadComponent: () => import('./money/expenses') },
          { path: 'team', loadComponent: () => import('./admin/team') },
          { path: 'settings', loadComponent: () => import('./admin/settings') },
          { path: 'journal', loadComponent: () => import('./admin/journal') },
        ],
      },
    ],
  },
] satisfies Routes;
