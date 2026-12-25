import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { NotificationsService } from '../../core/notifications/notifications.service';
import { Avatar } from '../../shared/ui/avatar-badge';
import { Icon, IconName } from '../../shared/ui/icon';

/** Canvas MobileMore: the bottom bar's "More" tab, so phones reach every page (Profile above all). */
@Component({
  selector: 'app-more',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, Avatar, Icon],
  styles: `
    .me { display: flex; align-items: center; gap: 12px; padding: 14px 16px; color: inherit; text-decoration: none; }
    .list { padding: 4px 0; overflow: hidden; }
    .item { display: flex; align-items: center; gap: 12px; width: 100%; min-height: 48px; padding: 0 16px; color: inherit; text-decoration: none;
      background: none; border: 0; font: inherit; text-align: left; cursor: pointer; }
    .item + .item { border-top: 1px solid var(--line); }
    .item:hover { background: var(--pri-soft); }
    .item .chev { margin-left: auto; color: var(--mut); }
    .stack { gap: 12px; max-width: 560px; }
  `,
  template: `
    <div class="page-head"><h1>More</h1></div>
    <div class="stack">
      <a class="box me" routerLink="/app/profile">
        <app-avatar [name]="auth.me()?.name ?? '?'" [size]="44" />
        <span class="grow">
          <b>{{ auth.me()?.name }}</b>
          <div class="mut small">{{ auth.me()?.orgRole }} · {{ auth.me()?.orgName }}</div>
        </span>
        <app-icon name="chevronRight" [size]="18" class="chev" />
      </a>
      <nav class="box list" aria-label="More pages">
        @for (l of links; track l.path) {
          <a class="item" [routerLink]="l.path"><app-icon [name]="l.icon" />{{ l.label }}<app-icon name="chevronRight" [size]="18" class="chev" /></a>
        }
        @if (auth.can('org.members.view')) {
          <a class="item" routerLink="/app/people"><app-icon name="people" />People<app-icon name="chevronRight" [size]="18" class="chev" /></a>
        }
        @if (auth.can('org.admin')) {
          <a class="item" routerLink="/app/admin"><app-icon name="settings" />Admin console<app-icon name="chevronRight" [size]="18" class="chev" /></a>
        }
      </nav>
      <div class="box list">
        <button type="button" class="item" (click)="signOut()"><app-icon name="close" />Sign out</button>
      </div>
    </div>
  `,
})
export class More {
  /** Signed-in user and auth calls. */
  protected readonly auth = inject(AuthService);
  /** Bell count and live notification pings (stopped on sign-out). */
  private readonly notes = inject(NotificationsService);
  /** Router, for navigation. */
  private readonly router = inject(Router);
  /** Pages listed on More (plan Task 0). */
  protected readonly links: { path: string; label: string; icon: IconName }[] = [
    { path: '/app/profile', label: 'Profile and appearance', icon: 'sliders' },
    { path: '/app/projects', label: 'Projects', icon: 'projects' },
    { path: '/app/filters', label: 'Filters', icon: 'filter' },
    { path: '/app/backlog', label: 'Backlog and sprints', icon: 'backlog' },
    { path: '/app/releases', label: 'Milestones and releases', icon: 'releases' },
    { path: '/app/qa', label: 'QA: test cases and runs', icon: 'qa' },
    { path: '/app/standup', label: 'Standup', icon: 'calendar' },
    { path: '/app/drive', label: 'Drive', icon: 'drive' },
    { path: '/app/workload', label: 'Workload', icon: 'workload' },
    { path: '/app/timesheet', label: 'Timesheet', icon: 'timesheet' },
    { path: '/app/notifications', label: 'Notifications', icon: 'bell' },
    { path: '/app/search', label: 'Search', icon: 'search' },
  ];

  /** Stops live notifications, signs out and goes to Sign in. */
  protected async signOut(): Promise<void> {
    await this.notes.stop();
    await this.auth.signOut();
    await this.router.navigateByUrl('/app/sign-in');
  }
}
