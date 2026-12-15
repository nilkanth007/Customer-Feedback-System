import { Routes } from '@angular/router';
import { authGuard, guestGuard, homeRedirectGuard, roleGuard } from './core/auth/guards';
import { Forbidden, NotFound } from './features/errors/error-pages';

export const routes: Routes = [
  { path: '', pathMatch: 'full', canActivate: [homeRedirectGuard], children: [] },
  { path: 'login', title: 'Sign in', canActivate: [guestGuard], loadComponent: () => import('./features/auth/login/login').then((m) => m.Login) },
  { path: 'register', title: 'Create account', canActivate: [guestGuard], loadComponent: () => import('./features/auth/register/register').then((m) => m.Register) },
  {
    path: 'feedback/new',
    title: 'Give feedback',
    canActivate: [roleGuard('Customer')],
    loadComponent: () => import('./features/feedback/submit-feedback/submit-feedback').then((m) => m.SubmitFeedback),
  },
  {
    path: 'feedback/mine',
    title: 'My feedback',
    canActivate: [authGuard, roleGuard('Customer')],
    loadComponent: () => import('./features/feedback/my-feedback/my-feedback').then((m) => m.MyFeedback),
  },
  {
    path: 'dashboard',
    title: 'Dashboard',
    canActivate: [roleGuard('StoreManager', 'Admin')],
    loadComponent: () => import('./features/dashboard/dashboard').then((m) => m.Dashboard),
  },
  {
    path: 'manage/feedback',
    title: 'All feedback',
    canActivate: [roleGuard('StoreManager', 'Admin')],
    loadComponent: () => import('./features/manage/feedback-list/feedback-list').then((m) => m.FeedbackList),
  },
  { path: 'forbidden', title: 'Access denied', component: Forbidden },
  { path: '**', title: 'Not found', component: NotFound },
];
