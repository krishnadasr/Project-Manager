import { isDevMode } from '@angular/core';
import { Routes } from '@angular/router';
import { authGuard } from './core/auth/auth.service';
import { homeRedirect } from './core/auth/home';
import { ACCOUNT_ROUTES } from './features/accounts/accounts.routes';
import { MARKETING_ROUTES } from './features/marketing/marketing.routes';

/**
 * A route that shows the "coming soon" page.
 * @param path URL path.
 * @param title Page title.
 * @param when When it arrives, shown on the page.
 */
const soon = (path: string, title: string, when = 'soon') => ({
  path,
  title,
  data: { title, when },
  loadComponent: () => import('./shared/coming-soon').then((m) => m.ComingSoon),
});

/** Top-level routes: the app under /app (public auth pages, then the signed-in shell), the public marketing site at the root. */
export const routes: Routes = [
  {
    path: 'app',
    children: [
      // Listed one by one (their components stay lazy): a path-'' parent here would swallow '/' and render nothing.
      ...ACCOUNT_ROUTES,
      { path: 'welcome', title: 'Set up your workspace', canActivate: [authGuard], loadComponent: () => import('./features/onboarding/welcome').then((m) => m.Welcome) },
      { path: 'unsubscribe', title: 'Unsubscribe', loadComponent: () => import('./features/notifications/unsubscribe').then((m) => m.Unsubscribe) },
      {
        path: '',
        loadComponent: () => import('./core/layout/shell').then((m) => m.Shell),
        canActivate: [authGuard],
        children: [
          { path: '', pathMatch: 'full', canActivate: [homeRedirect], children: [] },
          { path: 'my-day', title: 'My Day', loadComponent: () => import('./features/my-day/my-day').then((m) => m.MyDay) },
          { path: 'dashboard', title: 'Dashboard', loadComponent: () => import('./features/dashboard/dashboard').then((m) => m.Dashboard) },
          { path: 'dashboard/deep-dive', title: 'Deep dive', loadComponent: () => import('./features/dashboard/deep-dive').then((m) => m.DeepDive) },
          { path: 'projects', loadChildren: () => import('./features/projects/projects.routes').then((m) => m.PROJECT_ROUTES) },
          { path: 'tickets/new', title: 'New ticket', loadComponent: () => import('./features/tickets/create-ticket').then((m) => m.CreateTicket) },
          { path: 'tickets/:key', title: 'Ticket', loadComponent: () => import('./features/tickets/ticket-panel').then((m) => m.TicketPanel) },
          { path: 'board', title: 'Board', loadComponent: () => import('./features/board/board-home').then((m) => m.BoardHome) },
          { path: 'backlog', title: 'Backlog and sprints', data: { page: 'backlog' }, loadComponent: () => import('./features/board/board-home').then((m) => m.BoardHome) },
          { path: 'releases', title: 'Milestones and releases', data: { page: 'milestones' }, loadComponent: () => import('./features/board/board-home').then((m) => m.BoardHome) },
          { path: 'qa', title: 'QA', data: { page: 'qa' }, loadComponent: () => import('./features/board/board-home').then((m) => m.BoardHome) },
          { path: 'standup', title: 'Standup', data: { page: 'standup' }, loadComponent: () => import('./features/board/board-home').then((m) => m.BoardHome) },
          { path: 'drive', title: 'Drive', data: { page: 'drive' }, loadComponent: () => import('./features/board/board-home').then((m) => m.BoardHome) },
          { path: 'people', title: 'People', loadComponent: () => import('./features/people/people').then((m) => m.People) },
          { path: 'people/:id', title: 'Person', loadComponent: () => import('./features/people/person').then((m) => m.Person) },
          { path: 'workload', title: 'Workload', loadComponent: () => import('./features/workload/workload').then((m) => m.WorkloadPage) },
          { path: 'timesheet', title: 'Timesheet', loadComponent: () => import('./features/time/timesheet').then((m) => m.Timesheet) },
          { path: 'settings', pathMatch: 'full', redirectTo: 'profile' },
          { path: 'profile', title: 'Profile', loadComponent: () => import('./features/profile/profile').then((m) => m.Profile) },
          { path: 'admin/inbox', title: 'Beta inbox', loadComponent: () => import('./features/admin/inbox').then((m) => m.Inbox) },
          { path: 'admin/activation', title: 'Activation funnel', loadComponent: () => import('./features/admin/activation').then((m) => m.Activation) },
          { path: 'admin', loadChildren: () => import('./features/admin/admin.routes').then((m) => m.ADMIN_ROUTES) },
          { path: 'notifications', title: 'Notifications', loadComponent: () => import('./features/notifications/notifications').then((m) => m.Notifications) },
          { path: 'more', title: 'More', loadComponent: () => import('./features/more/more').then((m) => m.More) },
          { path: 'search', title: 'Search', loadComponent: () => import('./features/search/search-page').then((m) => m.SearchPage) },
          ...(isDevMode()
            ? [{ path: 'dev/ui', title: 'UI kit', loadComponent: () => import('./features/dev/ui-kit').then((m) => m.UiKit) }]
            : []),
          soon('**', 'Page not found', 'never: this page does not exist'),
        ],
      },
    ],
  },
  ...MARKETING_ROUTES,
];
