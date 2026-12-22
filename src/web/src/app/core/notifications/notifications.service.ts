import { HttpClient } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import type { HubConnection } from '@microsoft/signalr';
import { firstValueFrom } from 'rxjs';

export type NotificationKind =
  | 'Mention'
  | 'Assigned'
  | 'Blocked'
  | 'StatusChanged'
  | 'Escalated'
  | 'DueSoon'
  | 'Overdue'
  | 'RunAssigned'
  | 'QaFailed'
  | 'Standup'
  | 'Updates';
export type NotificationFilter = 'all' | 'mentions' | 'assigned' | 'blockers';
export type Channel = 'InApp' | 'Email' | 'Digest';

export interface AppNotification {
  id: string;
  kind: NotificationKind;
  ticketKey: string;
  ticketTitle: string;
  actorName: string;
  text: string | null;
  createdAt: string;
  read: boolean;
  /** App path it opens; missing = its ticket. */
  path?: string | null;
  /** Updates folded into it (Updates kind). */
  count?: number;
}

/** One row of the preferences grid (FR-10.3). */
export interface PrefRow {
  kind: NotificationKind;
  label: string;
  channels: Channel[];
  on: Channel[];
}

/** Notification settings of the signed-in user. */
export interface NotificationPrefs {
  kinds: PrefRow[];
  timeZone: string;
  /** 0 = Sunday … 6 = Saturday. */
  workingDays: number[];
  /** "HH:mm:ss"; null = no standup prompt. */
  standupAt: string | null;
}

/**
 * The sentence shown for a notification.
 * @param n The notification.
 */
export function describeNotification(n: AppNotification): string {
  const t = `${n.ticketKey} ${n.ticketTitle}`;
  switch (n.kind) {
    case 'Mention':
      return `${n.actorName} mentioned you on ${t}`;
    case 'Assigned':
      return `${n.actorName} assigned you ${t}`;
    case 'Blocked':
      return `${n.actorName} marked ${t} blocked`;
    case 'StatusChanged':
      return `${n.actorName} moved ${t} to ${n.text}`;
    case 'Escalated':
      return `${n.actorName}: ${t} is still blocked`;
    case 'DueSoon':
      return `${t} is due soon`;
    case 'Overdue':
      return `${t} is overdue`;
    case 'RunAssigned':
      return `${n.actorName} assigned you the test run ${n.ticketTitle}`;
    case 'QaFailed':
      return `${n.actorName} failed QA on ${t}`;
    case 'Standup':
      return `${n.actorName} posted a standup for ${n.ticketTitle}`;
    default:
      return `${n.count ?? 0} updates on ${t}`;
  }
}

/**
 * Bell count and live updates (FR-10). The server pings over SignalR ("notification") and we refetch,
 * so nothing private travels over the socket. SignalR's code loads only after sign-in.
 */
@Injectable({ providedIn: 'root' })
export class NotificationsService {
  /** HTTP client for API calls. */
  private readonly http = inject(HttpClient);
  /** Unread notification count shown on the bell. */
  readonly unread = signal(0);
  /** Bumped on every live ping so open lists can refresh. */
  readonly pings = signal(0);
  /** Live SignalR connection; null until started. */
  private hub: HubConnection | null = null;

  /** Loads the unread count and connects to the SignalR hub (once). */
  async start(): Promise<void> {
    await this.refreshCount();
    if (this.hub) return;
    // Digest, reminders and standup run in the user's time zone: the browser's, until they pick one in their profile.
    void firstValueFrom(this.http.put('/api/me/time-zone', { timeZone: Intl.DateTimeFormat().resolvedOptions().timeZone, auto: true })).catch(() => undefined);
    const signalR = await import('@microsoft/signalr');
    const hub = new signalR.HubConnectionBuilder()
      // Negotiate is a POST, so it needs the CSRF header like every other write.
      .withUrl('/api/hubs/notifications', { headers: { 'X-Requested-With': 'XMLHttpRequest' } })
      .withAutomaticReconnect()
      .configureLogging(signalR.LogLevel.Warning)
      .build();
    hub.on('notification', () => {
      void this.refreshCount();
      this.pings.update((n) => n + 1);
    });
    hub.onreconnected(() => void this.refreshCount());
    this.hub = hub;
    try {
      await hub.start();
    } catch {
      // Offline or blocked: the count still refreshes on navigation; withAutomaticReconnect only covers dropped links.
    }
  }

  /** Disconnects and clears the count (sign-out). */
  async stop(): Promise<void> {
    await this.hub?.stop();
    this.hub = null;
    this.unread.set(0);
  }

  /** Reloads the unread count. */
  async refreshCount(): Promise<void> {
    try {
      this.unread.set((await firstValueFrom(this.http.get<{ count: number }>('/api/notifications/unread-count'))).count);
    } catch {
      /* keep the last count */
    }
  }

  /**
   * Loads the notification list.
   * @param filter All or unread.
   */
  list(filter: NotificationFilter): Promise<AppNotification[]> {
    return firstValueFrom(this.http.get<AppNotification[]>('/api/notifications', { params: { filter } }));
  }

  /**
   * Marks one notification read.
   * @param id The notification id.
   */
  async markRead(id: string): Promise<void> {
    await firstValueFrom(this.http.post(`/api/notifications/${id}/read`, {}));
    await this.refreshCount();
  }

  /** Marks every notification read. */
  async markAllRead(): Promise<void> {
    await firstValueFrom(this.http.post('/api/notifications/read-all', {}));
    this.unread.set(0);
  }

  /** The signed-in user's notification settings. */
  prefs(): Promise<NotificationPrefs> {
    return firstValueFrom(this.http.get<NotificationPrefs>('/api/me/notifications'));
  }

  /**
   * Saves notification settings.
   * @param enabled "Kind.Channel" pairs that are on.
   * @param workingDays 0 = Sunday … 6 = Saturday.
   * @param standupAt "HH:mm" or null for no prompt.
   */
  savePrefs(enabled: string[], workingDays: number[], standupAt: string | null): Promise<NotificationPrefs> {
    return firstValueFrom(this.http.put<NotificationPrefs>('/api/me/notifications', { enabled, workingDays, standupAt }));
  }

  /**
   * Turns off one email setting from a signed link (no sign-in).
   * @param token The token from the link.
   */
  unsubscribe(token: string): Promise<{ setting: string }> {
    return firstValueFrom(this.http.post<{ setting: string }>('/api/public/unsubscribe', { token }));
  }
}
