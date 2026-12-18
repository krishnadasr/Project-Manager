import { HttpClient } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import type { HubConnection } from '@microsoft/signalr';
import { firstValueFrom } from 'rxjs';

export type NotificationKind = 'Mention' | 'Assigned' | 'Blocked';
export type NotificationFilter = 'all' | 'mentions' | 'assigned' | 'blockers';

export interface AppNotification {
  id: string;
  kind: NotificationKind;
  ticketKey: string;
  ticketTitle: string;
  actorName: string;
  text: string | null;
  createdAt: string;
  read: boolean;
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
}
