import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { ProjectsApi } from '../../features/projects/projects.api';
import { AuthService } from './auth.service';

/**
 * "/" → Dashboard for managers and leads (org Owner/Admin, or Project Manager / Team Lead somewhere: they can move any ticket),
 * My Day for everyone else (Developers, Testers, Viewers).
 */
export const homeRedirect: CanActivateFn = async () => {
  const router = inject(Router);
  const projects = inject(ProjectsApi);
  const role = inject(AuthService).me()?.orgRole;
  if (role === 'Owner' || role === 'Admin') return router.createUrlTree(['/app/dashboard']);
  try {
    const leads = (await projects.list()).some((p) => p.permissions.includes('ticket.transition.any'));
    return router.createUrlTree([leads ? '/app/dashboard' : '/app/my-day']);
  } catch {
    return router.createUrlTree(['/app/my-day']);
  }
};
