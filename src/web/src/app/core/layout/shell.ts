import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { BRAND } from '../brand';
import { ThemeService } from '../theme/theme.service';
import { PulseStrip } from '../../shared/pulse-strip/pulse-strip';
import { Avatar } from '../../shared/ui/avatar-badge';
import { Button, Field } from '../../shared/ui/button';
import { Icon, IconName } from '../../shared/ui/icon';
import { ToastHost, Toasts } from '../../shared/ui/toast';

interface NavItem {
  path: string;
  label: string;
  icon: IconName;
}

const NAV: NavItem[] = [
  { path: '/my-day', label: 'My Day', icon: 'myDay' },
  { path: '/dashboard', label: 'Dashboard', icon: 'dashboard' },
  { path: '/projects', label: 'Projects', icon: 'projects' },
  { path: '/board', label: 'Board', icon: 'board' },
  { path: '/backlog', label: 'Backlog and sprints', icon: 'backlog' },
  { path: '/releases', label: 'Releases', icon: 'releases' },
  { path: '/qa', label: 'QA', icon: 'qa' },
  { path: '/drive', label: 'Drive', icon: 'drive' },
  { path: '/workload', label: 'Workload', icon: 'workload' },
  { path: '/timesheet', label: 'Timesheet', icon: 'timesheet' },
];

/** App frame from the canvas: glass left nav, top bar, Pulse strip; mobile (<768px) gets the bottom tab bar. */
@Component({
  selector: 'app-shell',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterOutlet, RouterLink, RouterLinkActive, PulseStrip, Avatar, Button, Field, Icon, ToastHost],
  styleUrl: './shell.scss',
  templateUrl: './shell.html',
})
export class Shell {
  protected readonly brand = BRAND;
  protected readonly nav = NAV;
  protected readonly theme = inject(ThemeService);
  private readonly toasts = inject(Toasts);

  // shortcut: "New ticket" only confirms until Tickets (Task 5) provides the create dialog.
  protected newTicket(): void {
    this.toasts.show('Create ticket arrives with the Tickets feature.');
  }
}
