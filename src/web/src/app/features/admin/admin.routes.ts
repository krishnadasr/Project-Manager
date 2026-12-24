import { inject } from '@angular/core';
import { CanActivateFn, Router, Routes } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';

/** Owner and Org Admin only; the server refuses everyone else as well. */
const adminGuard: CanActivateFn = () => inject(AuthService).can('org.admin') || inject(Router).createUrlTree(['/app/people']);

/** Admin console sections (FR-12.1). */
export const ADMIN_ROUTES: Routes = [
  {
    path: '',
    canActivate: [adminGuard],
    loadComponent: () => import('./admin').then((m) => m.Admin),
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'members' },
      { path: 'members', title: 'Users and roles', loadComponent: () => import('./members').then((m) => m.Members) },
      { path: 'teams', title: 'Teams', loadComponent: () => import('./teams').then((m) => m.Teams) },
      { path: 'organization', title: 'Organization', loadComponent: () => import('./org-settings').then((m) => m.OrgSettings) },
      { path: 'theme', title: 'Theme', loadComponent: () => import('./theme').then((m) => m.ThemePage) },
      { path: 'workflows', title: 'Workflow templates', loadComponent: () => import('./workflows').then((m) => m.Workflows) },
      { path: 'integrations', title: 'Integrations', loadComponent: () => import('./admin-status').then((m) => m.IntegrationsStatus) },
      { path: 'storage', title: 'Storage', loadComponent: () => import('./admin-status').then((m) => m.StorageStatus) },
      { path: 'emails', title: 'Email queue', loadComponent: () => import('./admin-status').then((m) => m.EmailStatus) },
      { path: 'audit', title: 'Audit log', loadComponent: () => import('./audit').then((m) => m.Audit) },
      { path: 'data', title: 'Import and export', loadComponent: () => import('./admin-status').then((m) => m.DataStatus) },
    ],
  },
];
