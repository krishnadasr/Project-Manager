import { Routes } from '@angular/router';
import { authGuard, guestGuard } from '../../core/auth/auth.service';

/** Public account pages (outside the app shell). */
export const ACCOUNT_ROUTES: Routes = [
  { path: 'sign-in', title: 'Sign in', canActivate: [guestGuard], loadComponent: () => import('./sign-in').then((m) => m.SignIn) },
  { path: 'sign-up', title: 'Create your workspace', canActivate: [guestGuard], loadComponent: () => import('./sign-up').then((m) => m.SignUp) },
  { path: 'verify-email', title: 'Verify your email', loadComponent: () => import('./verify-email').then((m) => m.VerifyEmail) },
  { path: 'forgot-password', title: 'Reset your password', loadComponent: () => import('./password').then((m) => m.ForgotPassword) },
  { path: 'reset-password', title: 'Choose a new password', loadComponent: () => import('./password').then((m) => m.ResetPassword) },
  { path: 'two-factor', title: 'Set up two-factor', canActivate: [authGuard], loadComponent: () => import('./two-factor-page').then((m) => m.TwoFactorPage) },
  { path: 'accept-invite', title: 'Join a workspace', loadComponent: () => import('./accept-invite').then((m) => m.AcceptInvite) },
];
