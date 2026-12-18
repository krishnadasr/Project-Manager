import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { CdkMenu, CdkMenuItem, CdkMenuTrigger } from '@angular/cdk/menu';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthService } from '../auth/auth.service';
import { NotificationsService } from '../notifications/notifications.service';
import { BRAND } from '../brand';
import { ThemeService } from '../theme/theme.service';
import { PulseStrip } from '../../shared/pulse-strip/pulse-strip';
import { Avatar, initials } from '../../shared/ui/avatar-badge';
import { Button, Field } from '../../shared/ui/button';
import { Icon, IconName } from '../../shared/ui/icon';
import { Overlays } from '../../shared/ui/overlays';
import { ToastHost } from '../../shared/ui/toast';

interface NavItem {
  path: string;
  label: string;
  icon: IconName;
}

/** Sidebar and bottom-bar navigation items. */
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
  imports: [CdkMenu, CdkMenuItem, CdkMenuTrigger, RouterOutlet, RouterLink, RouterLinkActive, PulseStrip, Avatar, Button, Field, Icon, ToastHost],
  styleUrl: './shell.scss',
  templateUrl: './shell.html',
})
export class Shell {
  /** Product name, for the template. */
  protected readonly brand = BRAND;
  /** Navigation items, for the template. */
  protected readonly nav = NAV;
  /** Light/dark theme. */
  protected readonly theme = inject(ThemeService);
  /** Signed-in user and auth calls. */
  protected readonly auth = inject(AuthService);
  /** Name → initials, for the account button. */
  protected readonly initials = initials;
  /** Router, for navigation. */
  private readonly router = inject(Router);
  /** Opens dialogs and side panels. */
  private readonly overlays = inject(Overlays);
  /** Bell count and live notification pings. */
  protected readonly notes = inject(NotificationsService);

  /** Starts live notifications for the signed-in shell. */
  constructor() {
    void this.notes.start();
  }

  /** Stops live notifications, signs out and goes to Sign in. */
  protected async signOut(): Promise<void> {
    await this.notes.stop();
    await this.auth.signOut();
    await this.router.navigateByUrl('/sign-in');
  }

  /** Opens the New ticket dialog (its code loads on first use). */
  protected newTicket(): void {
    // Lazy: the dialog's code loads only when someone creates a ticket.
    void import('../../features/tickets/create-ticket').then(({ CreateTicket }) => this.overlays.openDialog(CreateTicket, {}, 'New ticket'));
  }
}
