import { Routes } from '@angular/router';

export const PROJECT_ROUTES: Routes = [
  { path: '', title: 'Projects', loadComponent: () => import('./projects-list').then((m) => m.ProjectsList) },
  { path: 'new', title: 'Create project', loadComponent: () => import('./create-project').then((m) => m.CreateProject) },
  { path: ':id', title: 'Project', loadComponent: () => import('../tickets/project-tickets').then((m) => m.ProjectTickets) },
  { path: ':id/settings', pathMatch: 'full', redirectTo: ':id/settings/general' },
  { path: ':id/settings/:tab', title: 'Project settings', loadComponent: () => import('./project-settings').then((m) => m.ProjectSettings) },
];
