import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { problem } from '../../core/api/api';
import { localToday } from '../../core/api/work';
import { Button } from '../../shared/ui/button';
import { Card } from '../../shared/ui/card';
import { Icon } from '../../shared/ui/icon';
import { Toasts } from '../../shared/ui/toast';
import { RunningTimer, TimeApi, WeekEntry, formatMinutes, isoDay, mondayOf } from './time.api';

/** Timesheet (canvas Timesheet / MobileTime, light version): my entries this week grouped by day, and the running timer. */
@Component({
  selector: 'app-timesheet',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Button, Card, DatePipe, Icon, RouterLink],
  styles: `
    .days { display: flex; flex-direction: column; gap: 12px; max-width: 820px; }
    .entry { display: flex; gap: 10px; align-items: baseline; padding: 6px 0; border-top: 1px solid var(--line); }
    .entry:first-of-type { border-top: 0; }
    .key { font-weight: 600; color: var(--link); width: 72px; flex-shrink: 0; }
    .dur { width: 64px; text-align: right; font-weight: 600; flex-shrink: 0; }
    .timer { display: flex; align-items: center; gap: 12px; flex-wrap: wrap; }
  `,
  template: `
    <div class="page-head">
      <h1 class="grow">Timesheet</h1>
      <div class="row-wrap">
        <button appButton="icon" type="button" aria-label="Previous week" (click)="shift(-7)"><app-icon name="chevronDown" [size]="16" style="transform:rotate(90deg)" /></button>
        <span class="num">Week of {{ start() | date: 'd MMM' }}</span>
        <button appButton="icon" type="button" aria-label="Next week" (click)="shift(7)"><app-icon name="chevronRight" [size]="16" /></button>
      </div>
    </div>

    <div class="days">
      @if (timer(); as t) {
        <app-card tint="pri">
          <div class="timer">
            <span class="dot" style="background:var(--ok)"></span>
            <span class="grow">Timer running on
              @if (t.key) { <a [routerLink]="['/app/tickets', t.key]">{{ t.key }} {{ t.title }}</a> } @else { a ticket }
              since {{ t.startedAt | date: 'HH:mm' }}
            </span>
            <button appButton="primary" type="button" (click)="stop()">Stop and log</button>
          </div>
        </app-card>
      }

      <div class="mut small">Total this week: <b class="num">{{ fmt(total()) }}</b> · Log time from any ticket.</div>

      @for (d of days(); track d.day) {
        <app-card>
          <div class="row-wrap"><h2 class="grow" style="margin:0;font-size:14px">{{ d.day | date: 'EEEE d MMM' }}</h2><b class="num small">{{ fmt(d.minutes) }}</b></div>
          @for (e of d.entries; track e.id) {
            <div class="entry small">
              @if (e.key) {
                <a class="key num" [routerLink]="['/app/tickets', e.key]">{{ e.key }}</a>
              } @else {
                <span class="key mut">—</span>
              }
              <span class="grow">{{ e.title ?? 'A ticket you can no longer open' }}{{ e.note ? ' · ' + e.note : '' }}</span>
              <span class="dur num">{{ fmt(e.minutes) }}</span>
            </div>
          }
        </app-card>
      } @empty {
        <app-card><div class="mut">No time logged this week. Open a ticket and use Log time or Start timer.</div></app-card>
      }
      <div class="later">Timesheet reports, team view, approvals and export come later.</div>
    </div>
  `,
})
export class Timesheet {
  /** Time API client. */
  private readonly api = inject(TimeApi);
  /** Shows toast messages. */
  private readonly toasts = inject(Toasts);
  protected readonly fmt = formatMinutes;
  /** Monday of the week shown. */
  protected readonly start = signal(mondayOf(localToday()));
  /** The week's entries. */
  protected readonly entries = signal<WeekEntry[]>([]);
  /** The running timer. */
  protected readonly timer = signal<RunningTimer | null>(null);
  /** Days with entries, newest first. */
  protected readonly days = computed(() => {
    const byDay = new Map<string, WeekEntry[]>();
    for (const e of this.entries()) byDay.set(e.day, [...(byDay.get(e.day) ?? []), e]);
    return [...byDay.entries()]
      .sort(([a], [b]) => b.localeCompare(a))
      .map(([day, entries]) => ({ day, entries, minutes: entries.reduce((s, e) => s + e.minutes, 0) }));
  });
  /** Minutes this week. */
  protected readonly total = computed(() => this.entries().reduce((s, e) => s + e.minutes, 0));

  /** Loads the week whenever it changes. */
  constructor() {
    effect(() => void this.load(this.start()));
  }

  /**
   * Moves a week back or forward.
   * @param days -7 or 7.
   */
  protected shift(days: number): void {
    const d = new Date(`${this.start()}T00:00:00`);
    d.setDate(d.getDate() + days);
    this.start.set(isoDay(d));
  }

  /**
   * Loads the week and the timer.
   * @param start Monday.
   */
  private async load(start: string): Promise<void> {
    try {
      const [entries, timer] = await Promise.all([this.api.week(start), this.api.timer()]);
      this.entries.set(entries);
      this.timer.set(timer);
    } catch (e) {
      this.toasts.show(problem(e).title);
    }
  }

  /** Stops the timer and reloads. */
  protected async stop(): Promise<void> {
    try {
      const r = await this.api.stop();
      this.toasts.show(`${formatMinutes(r.minutes)} logged.`);
    } catch (e) {
      this.toasts.show(problem(e).title);
    }
    await this.load(this.start());
  }
}
