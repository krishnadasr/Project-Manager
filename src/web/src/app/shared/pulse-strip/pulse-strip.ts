import { ChangeDetectionStrategy, Component, DestroyRef, computed, effect, inject, signal } from '@angular/core';
import { NavigationEnd, Router, RouterLink } from '@angular/router';
import { filter } from 'rxjs';
import { Pulse, WorkApi } from '../../core/api/work';
import { NotificationsService } from '../../core/notifications/notifications.service';
import { Icon } from '../ui/icon';

/** localStorage key for the collapsed state. */
const KEY = 'pm.pulse.collapsed';

/** Collapsible Pulse strip under the top bar (FR-8.1): live counts across the projects you can see. */
@Component({
  selector: 'app-pulse-strip',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Icon, RouterLink],
  styles: `
    .strip { display: flex; align-items: center; gap: 8px; padding: 6px 6px 6px 14px; border-radius: 18px; overflow-x: auto; }
    .title { font-size: 12px; letter-spacing: 0.06em; text-transform: uppercase; color: var(--sand-ink); }
    .grow { flex-grow: 1; }
    .pill { flex: none; }
    .pill.hot { color: var(--block); border-color: var(--block); font-weight: 600; }
  `,
  template: `
    <div class="strip glass" role="region" aria-label="Pulse">
      <b class="title">Pulse</b>
      @if (!collapsed()) {
        @for (p of items(); track p.label) {
          <a routerLink="/app/dashboard/deep-dive" [queryParams]="{ metric: p.metric, list: 1 }" class="pill" [class.hot]="p.hot"><span class="dot" [style.background]="'var(--' + p.tone + ')'"></span>{{ p.label }} <b class="num">{{ p.count }}</b></a>
        }
      }
      <div class="grow"></div>
      <button
        type="button"
        class="wbtn"
        [attr.aria-label]="collapsed() ? 'Expand Pulse strip' : 'Collapse Pulse strip'"
        [attr.aria-expanded]="!collapsed()"
        (click)="toggle()"
      >
        <app-icon [name]="collapsed() ? 'chevronDown' : 'chevronUp'" [size]="16" />
      </button>
    </div>
  `,
})
export class PulseStrip {
  /** My Day and Pulse API client. */
  private readonly api = inject(WorkApi);
  /** Loaded counts; null until first load. */
  private readonly pulse = signal<Pulse | null>(null);
  // shortcut: "Projects at risk" / "On track" need the health score (January); only real counts show until then.
  protected readonly items = computed(() => {
    const p = this.pulse();
    return p
      ? [
          { label: 'Blocked', metric: 'Blocked', count: p.blocked, tone: 'block', hot: false },
          ...(p.escalated ? [{ label: 'Escalated', metric: 'Blocked', count: p.escalated, tone: 'block', hot: true }] : []),
          { label: 'Overdue', metric: 'Overdue', count: p.overdue, tone: 'late', hot: false },
          { label: 'Due today', metric: 'DueSoon', count: p.dueToday, tone: 'pri', hot: false },
        ]
      : [];
  });
  /** True when the strip is collapsed. */
  protected readonly collapsed = signal(localStorage.getItem(KEY) === '1');

  /** Reloads the counts on every navigation and on each live notification. */
  constructor() {
    const sub = inject(Router)
      .events.pipe(filter((e) => e instanceof NavigationEnd))
      .subscribe(() => void this.load());
    inject(DestroyRef).onDestroy(() => sub.unsubscribe());
    const notes = inject(NotificationsService);
    effect(() => {
      notes.pings(); // a block or assignment elsewhere changes the counts
      void this.load();
    });
  }

  /** Collapses or expands the strip and remembers it. */
  protected toggle(): void {
    this.collapsed.update((c) => !c);
    localStorage.setItem(KEY, this.collapsed() ? '1' : '0');
  }

  /** Loads the counts (keeps the old ones on error). */
  private async load(): Promise<void> {
    try {
      this.pulse.set(await this.api.pulse());
    } catch {
      /* keep the last counts */
    }
  }
}
