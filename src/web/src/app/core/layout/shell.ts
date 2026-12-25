import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { CdkMenu, CdkMenuItem, CdkMenuTrigger } from '@angular/cdk/menu';
import { DatePipe } from '@angular/common';
import { toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter, map } from 'rxjs';
import { AuthService } from '../auth/auth.service';
import { NotificationsService } from '../notifications/notifications.service';
import { BRAND } from '../brand';
import { ThemeService } from '../theme/theme.service';
import { PulseStrip } from '../../shared/pulse-strip/pulse-strip';
import { Avatar, initials } from '../../shared/ui/avatar-badge';
import { Button } from '../../shared/ui/button';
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
  { path: '/app/my-day', label: 'My Day', icon: 'myDay' },
  { path: '/app/dashboard', label: 'Dashboard', icon: 'dashboard' },
  { path: '/app/projects', label: 'Projects', icon: 'projects' },
  { path: '/app/board', label: 'Board', icon: 'board' },
  { path: '/app/filters', label: 'Filters', icon: 'filter' },
  { path: '/app/backlog', label: 'Backlog and sprints', icon: 'backlog' },
  { path: '/app/releases', label: 'Releases', icon: 'releases' },
  { path: '/app/qa', label: 'QA', icon: 'qa' },
  { path: '/app/drive', label: 'Drive', icon: 'drive' },
  { path: '/app/workload', label: 'Workload', icon: 'workload' },
  { path: '/app/timesheet', label: 'Timesheet', icon: 'timesheet' },
];

/** Project sub-pages with a nav item of their own. */
const PROJECT_NAV: Record<string, string> = { '': 'board', backlog: 'backlog', milestones: 'releases', qa: 'qa', drive: 'drive' };

/**
 * The address the nav compares with: a project's board, backlog, releases, QA or Drive count as that item, not as Projects.
 * @param url Router URL.
 */
export function navUrl(url: string): string {
  const path = url.split(/[?#]/)[0];
  const [, id, page = ''] = /^\/app\/projects\/([^/]+)\/?([^/]*)/.exec(path) ?? [];
  return id && id !== 'new' && page in PROJECT_NAV ? `/app/${PROJECT_NAV[page]}` : path;
}

/** App frame from the canvas: glass left nav, top bar, Pulse strip; mobile (<768px) gets the bottom tab bar. */
@Component({
  selector: 'app-shell',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CdkMenu, CdkMenuItem, CdkMenuTrigger, DatePipe, RouterOutlet, RouterLink, RouterLinkActive, PulseStrip, Avatar, Button, Icon, ToastHost],
  host: { '(document:keydown)': 'onKey($event)' },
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

  /** Where we are, for the nav highlight. */
  private readonly url = toSignal(this.router.events.pipe(filter((e) => e instanceof NavigationEnd), map((e) => navUrl(e.urlAfterRedirects))), { initialValue: navUrl(this.router.url) });
  /**
   * True when a nav item is the current section.
   * @param path The item's path.
   */
  protected readonly isOn = (path: string): boolean => this.url() === path || this.url().startsWith(path + '/');
  /** Mac shows ⌘ K. */
  protected readonly mac = /Mac|iPhone|iPad/.test(navigator.platform);
  private searchOpen = false;

  /** Starts live notifications for the signed-in shell. */
  constructor() {
    void this.notes.start();
  }

  /**
   * Ctrl+K (Cmd+K on Mac) opens search from anywhere.
   * @param e The key event.
   */
  protected onKey(e: KeyboardEvent): void {
    if (e.key.toLowerCase() === 'k' && (e.ctrlKey || e.metaKey) && !e.altKey && !e.shiftKey) {
      e.preventDefault();
      this.openSearch();
    }
  }

  /** Opens the quick search palette (lazy, once at a time). */
  protected openSearch(): void {
    if (this.searchOpen) return;
    this.searchOpen = true;
    void import('../../features/search/search-palette').then(({ SearchPalette }) =>
      this.overlays.openDialog(SearchPalette, {}, 'Search').closed.subscribe(() => (this.searchOpen = false)),
    );
  }

  /** Stops live notifications, signs out and goes to Sign in. */
  protected async signOut(): Promise<void> {
    await this.notes.stop();
    await this.auth.signOut();
    await this.router.navigateByUrl('/app/sign-in');
  }

  /** Opens the New ticket dialog (its code loads on first use). */
  protected newTicket(): void {
    // Lazy: the dialog's code loads only when someone creates a ticket.
    void import('../../features/tickets/create-ticket').then(({ CreateTicket }) => this.overlays.openDialog(CreateTicket, { projectId: this.router.url.match(/\/projects\/([0-9a-f-]{36})/)?.[1] }, 'New ticket'));
  }
}
