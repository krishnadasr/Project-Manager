import { Routes } from '@angular/router';

/** Routes under /projects: list, create, board, milestones, QA, standup, backlog, settings. */
export const PROJECT_ROUTES: Routes = [
  { path: '', title: 'Projects', loadComponent: () => import('./projects-list').then((m) => m.ProjectsList) },
  { path: 'new', title: 'Create project', loadComponent: () => import('./create-project').then((m) => m.CreateProject) },
  { path: ':id', title: 'Board', loadComponent: () => import('../board/project-board').then((m) => m.ProjectBoard) },
  { path: ':id/drive', title: 'Drive', loadComponent: () => import('../drive/drive').then((m) => m.Drive) },
  { path: ':id/milestones', title: 'Milestones and releases', loadComponent: () => import('../milestones/milestones').then((m) => m.Milestones) },
  { path: ':id/milestones/:milestoneId', title: 'Milestone', loadComponent: () => import('../milestones/milestones').then((m) => m.MilestoneDetail) },
  { path: ':id/milestones/:milestoneId/readiness', title: 'Release readiness', loadComponent: () => import('../qa/qa-run').then((m) => m.Readiness) },
  { path: ':id/qa', title: 'QA', loadComponent: () => import('../qa/qa').then((m) => m.Qa) },
  { path: ':id/qa/runs/:runId', title: 'Test run', loadComponent: () => import('../qa/qa-run').then((m) => m.QaRun) },
  { path: ':id/standup', title: 'Standup', loadComponent: () => import('../standup/standup').then((m) => m.Standup) },
  { path: ':id/activity', title: 'Activity', loadComponent: () => import('./project-activity').then((m) => m.ProjectActivity) },
  { path: ':id/backlog', title: 'Backlog and sprints', loadComponent: () => import('../backlog/backlog').then((m) => m.Backlog) },
  { path: ':id/settings', pathMatch: 'full', redirectTo: ':id/settings/general' },
  { path: ':id/settings/:tab', title: 'Project settings', loadComponent: () => import('./project-settings').then((m) => m.ProjectSettings) },
];
