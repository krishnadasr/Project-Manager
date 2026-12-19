import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, effect, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { AppNotification, NotificationFilter, NotificationsService } from '../../core/notifications/notifications.service';
import { Avatar } from '../../shared/ui/avatar-badge';
import { Button } from '../../shared/ui/button';

/** All / Unread tabs. */
const FILTERS: { value: NotificationFilter; label: string }[] = [
  { value: 'all', label: 'All' },
  { value: 'mentions', label: 'Mentions' },
  { value: 'assigned', label: 'Assigned to me' },
  { value: 'blockers', label: 'Blockers' },
];

/** Canvas Notifications + MobileNotifications (FR-10.1, FR-10.2). */
@Component({
  selector: 'app-notifications',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, Avatar, Button],
  styles: `
    .item { all: unset; box-sizing: border-box; width: 100%; display: grid; grid-template-columns: 32px 1fr auto; gap: 10px; align-items: start; padding: 12px 14px; border-top: 1px solid var(--line); cursor: pointer; }
    .item:first-child { border-top: 0; }
    .item:hover { background: var(--pri-soft); }
    .item:focus-visible { outline: 2px solid var(--pri); outline-offset: -2px; }
    .unread .what { font-weight: 600; }
    .quote { color: var(--mut); font-size: 13px; overflow-wrap: anywhere; }
    .dot { width: 8px; height: 8px; border-radius: 4px; background: var(--pri); margin-top: 6px; }
  `,
  template: `
    <div class="page-head">
      <h1>Notifications</h1>
      <div class="grow"></div>
      <button appButton type="button" [disabled]="svc.unread() === 0" (click)="readAll()">Mark all read</button>
    </div>
    <div class="seg glass" role="tablist" aria-label="Filter" style="margin-bottom:14px">
      @for (f of filters; track f.value) {
        <button type="button" role="tab" [attr.aria-selected]="filter() === f.value" (click)="filter.set(f.value)">{{ f.label }}</button>
      }
    </div>
    <section class="box" style="overflow:hidden">
      @for (n of items(); track n.id) {
        <button type="button" class="item" [class.unread]="!n.read" (click)="open(n)">
          <app-avatar [name]="n.actorName" [size]="32" />
          <span>
            <span class="what">{{ describe(n) }}</span>
            @if (n.text) {
              <span class="quote"><br />“{{ n.text }}”</span>
            }
            <span class="mut small"><br />{{ n.createdAt | date: 'd MMM, HH:mm' }}</span>
          </span>
          @if (!n.read) {
            <span class="dot" aria-label="Unread"></span>
          }
        </button>
      } @empty {
        <div class="stack" style="padding:20px">
          <b>{{ loaded() ? 'You’re all caught up.' : 'Loading…' }}</b>
          @if (loaded()) {
            <div class="mut">Mentions and tickets assigned to you show up here.</div>
          }
        </div>
      }
    </section>
    <div class="later" style="margin-top:12px">Email and daily-summary choices per type move to Profile in January. Beta: email for mentions only.</div>
  `,
})
export class Notifications {
  /** Bell count and live notification pings. */
  protected readonly svc = inject(NotificationsService);
  /** Router, for navigation. */
  private readonly router = inject(Router);
  /** Filter tabs, for the template. */
  protected readonly filters = FILTERS;
  /** Selected filter. */
  protected readonly filter = signal<NotificationFilter>('all');
  /** Loaded notifications. */
  protected readonly items = signal<AppNotification[]>([]);
  /** True once the first load has finished. */
  protected readonly loaded = signal(false);

  /** Loads the list when the filter changes or a live notification arrives. */
  constructor() {
    effect(() => {
      this.svc.pings(); // live: reload when a new one arrives
      void this.load(this.filter());
    });
  }

  /**
   * The sentence shown for a notification.
   * @param n The notification.
   */
  protected describe(n: AppNotification): string {
    switch (n.kind) {
      case 'Mention':
        return `${n.actorName} mentioned you on ${n.ticketKey} ${n.ticketTitle}`;
      case 'Assigned':
        return `${n.actorName} assigned you ${n.ticketKey} ${n.ticketTitle}`;
      default:
        return `${n.actorName} marked ${n.ticketKey} ${n.ticketTitle} blocked`;
    }
  }

  /**
   * Marks it read and opens its ticket.
   * @param n The notification.
   */
  protected async open(n: AppNotification): Promise<void> {
    if (!n.read) await this.svc.markRead(n.id);
    await this.router.navigate(['/app/tickets', n.ticketKey]);
  }

  /** Marks all read and reloads. */
  protected async readAll(): Promise<void> {
    await this.svc.markAllRead();
    await this.load(this.filter());
  }

  /**
   * Loads the list.
   * @param filter All or unread.
   */
  private async load(filter: NotificationFilter): Promise<void> {
    this.items.set(await this.svc.list(filter));
    this.loaded.set(true);
  }
}
