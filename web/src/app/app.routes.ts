import { Routes } from '@angular/router';
import { signedInGuard, staffGuard } from './core/session';

export const routes: Routes = [
  { path: '', pathMatch: 'full', loadComponent: () => import('./storefront/home') },
  {
    path: 'a/:agency',
    loadComponent: () => import('./storefront/agency-shell'),
    children: [
      { path: '', pathMatch: 'full', loadComponent: () => import('./storefront/offers') },
      { path: 'book/:vehicle', loadComponent: () => import('./storefront/checkout') },
      { path: 'contract/:secret', loadComponent: () => import('./storefront/shared-contract') },
      { path: 'terms', loadComponent: () => import('./storefront/terms') },
      {
        path: 'me',
        canActivate: [signedInGuard],
        loadComponent: () => import('./storefront/my-reservations'),
      },
      {
        path: 'me/:id',
        canActivate: [signedInGuard],
        loadComponent: () => import('./storefront/my-reservation'),
      },
    ],
  },
  { path: 'credits', loadComponent: () => import('./storefront/credits') },
  { path: 'sign-in', loadComponent: () => import('./account/sign-in') },
  { path: 'register', loadComponent: () => import('./account/register') },
  { path: 'forgot-password', loadComponent: () => import('./account/forgot-password') },
  { path: 'reset/:token', loadComponent: () => import('./account/reset-password') },
  { path: 'new-agency', loadComponent: () => import('./account/new-agency') },
  { path: 'invitation/:token', loadComponent: () => import('./account/invitation') },
  {
    path: 'account',
    canActivate: [signedInGuard],
    loadComponent: () => import('./account/my-account'),
  },
  {
    path: 'office/:agency',
    canActivate: [staffGuard],
    loadChildren: () => import('./office/office.routes'),
  },
  {
    path: 'style',
    title: 'Fleetly, le style',
    loadComponent: () => import('./style-guide/style-guide').then((page) => page.StyleGuide),
  },
  { path: 'unavailable', loadComponent: () => import('./account/unavailable') },
  { path: '**', loadComponent: () => import('./account/nowhere') },
];
