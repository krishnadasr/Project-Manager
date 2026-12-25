import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { Icon, IconName } from '../../shared/ui/icon';
import { InView } from '../../shared/ui/in-view';

/** Admin console frame: section list beside the section (canvas OrgUsers side navigation). */
@Component({
  selector: 'app-admin',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, RouterLinkActive, RouterOutlet, Icon, InView],
  styles: `
    .layout { display: grid; grid-template-columns: 210px minmax(0, 1fr); gap: 20px; align-items: start; }
    nav { display: flex; flex-direction: column; gap: 2px; padding: 8px; }
    nav a { display: flex; align-items: center; gap: 10px; min-height: 40px; padding: 0 12px; border-radius: 12px; color: var(--ink); text-decoration: none; white-space: nowrap; }
    nav a:hover { background: var(--sub); }
    nav a.on { background: var(--pri-soft); color: var(--pri); font-weight: 600; }
    @media (max-width: 1000px) {
      .layout { grid-template-columns: minmax(0, 1fr); gap: 12px; }
      nav { flex-direction: row; overflow-x: auto; }
    }
  `,
  template: `
    <div class="layout">
      <nav class="box" aria-label="Admin console">
        @for (s of sections; track s.path) {
          <a [routerLink]="s.path" routerLinkActive="on" #link="routerLinkActive" ariaCurrentWhenActive="page" [appInView]="link.isActive"><app-icon [name]="s.icon" [size]="16" />{{ s.label }}</a>
        }
      </nav>
      <div><router-outlet /></div>
    </div>
  `,
})
export class Admin {
  /** Sections in canvas order. */
  protected readonly sections: { path: string; label: string; icon: IconName }[] = [
    { path: 'members', label: 'Users and roles', icon: 'workload' },
    { path: 'teams', label: 'Teams', icon: 'projects' },
    { path: 'organization', label: 'Organization', icon: 'settings' },
    { path: 'theme', label: 'Theme', icon: 'sun' },
    { path: 'workflows', label: 'Workflow templates', icon: 'workflow' },
    { path: 'integrations', label: 'Integrations', icon: 'git' },
    { path: 'storage', label: 'Storage', icon: 'drive' },
    { path: 'emails', label: 'Email queue', icon: 'bell' },
    { path: 'audit', label: 'Audit log', icon: 'list' },
    { path: 'data', label: 'Import and export', icon: 'download' },
  ];
}
