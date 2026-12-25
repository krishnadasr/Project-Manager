import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { ActiveSprint } from '../backlog/sprints.api';

/** Chart box in SVG units (scales to its container). */
const W = 560;
const H = 160;
const PAD = { l: 34, r: 52, t: 10, b: 24 };

/** Sprint burn-up (canvas DashProject): scope line (context, dashed) and done line (series colour); a hidden table has the numbers. */
@Component({
  selector: 'app-burnup',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe],
  styles: `
    :host { display: block; max-width: 760px; } /* wider, the chart text outgrows the page text */
    svg { width: 100%; height: auto; display: block; overflow: visible; }
    .grid { stroke: var(--line); }
    .axis { fill: var(--mut); font-size: 11px; }
    .scope { fill: none; stroke: var(--mut); stroke-width: 1.5; stroke-dasharray: 5 4; }
    .done { fill: none; stroke: var(--chart-1); stroke-width: 2; stroke-linejoin: round; }
    .end { font-size: 11px; fill: var(--ink); }
  `,
  template: `
    @let d = data();
    <svg [attr.viewBox]="'0 0 ' + w + ' ' + h" role="img" [attr.aria-label]="summary()">
      @for (t of ticks(); track t.v) {
        <line class="grid" [attr.x1]="pad.l" [attr.x2]="w - pad.r" [attr.y1]="t.y" [attr.y2]="t.y" />
        <text class="axis" [attr.x]="pad.l - 6" [attr.y]="t.y + 4" text-anchor="end">{{ t.v }}</text>
      }
      <text class="axis" [attr.x]="pad.l" [attr.y]="h - 6">{{ d.startDate | date: 'd MMM' }}</text>
      <text class="axis" [attr.x]="w - pad.r" [attr.y]="h - 6" text-anchor="end">{{ d.endDate | date: 'd MMM' }}</text>
      <polyline class="scope" [attr.points]="line('scope')" />
      <polyline class="done" [attr.points]="line('done')" />
      @if (last(); as l) {
        <text class="end" [attr.x]="l.x + 6" [attr.y]="y(l.scope) + 4">Scope</text>
        <text class="end" [attr.x]="l.x + 6" [attr.y]="y(l.done) + 4">Done</text>
      }
    </svg>
    <table class="sr-only">
      <caption>Burn-up of {{ d.name }} in {{ d.unit }}</caption>
      <tr><th>Day</th><th>Scope</th><th>Done</th></tr>
      @for (p of points(); track p.date) {
        <tr><td>{{ p.date | date: 'EEE d MMM' }}</td><td>{{ p.scope }}</td><td>{{ p.done }}</td></tr>
      }
    </table>
  `,
})
export class Burnup {
  /** The active sprint with its days (scope and actual remaining per day). */
  readonly data = input.required<ActiveSprint>();
  protected readonly w = W;
  protected readonly h = H;
  protected readonly pad = PAD;
  /** Days up to today: scope, and done = scope − remaining. */
  protected readonly points = computed(() =>
    this.data()
      .days.map((d, i) => ({ i, date: d.date, scope: d.scope ?? null, done: d.scope === null || d.actual === null ? null : Math.max(0, d.scope - d.actual) }))
      .filter((p): p is { i: number; date: string; scope: number; done: number } => p.scope !== null && p.done !== null),
  );
  /** Top of the y axis. */
  private readonly max = computed(() => Math.max(1, this.data().committed, ...this.points().map((p) => p.scope)));
  /** Gridlines at 0, half and max. */
  protected readonly ticks = computed(() => [0, Math.round(this.max() / 2), Math.round(this.max())].map((v) => ({ v, y: this.y(v) })));
  /** Last plotted day, for the line labels. */
  protected readonly last = computed(() => {
    const p = this.points().at(-1);
    return p ? { x: this.x(p.i), scope: p.scope, done: p.done } : null;
  });
  /** Screen-reader summary. */
  protected readonly summary = computed(() => {
    const l = this.last();
    return l ? `Burn-up: ${l.done} of ${l.scope} ${this.data().unit} done` : 'Burn-up: no days yet';
  });

  /**
   * SVG points of one line.
   * @param key Scope or done.
   */
  protected line(key: 'scope' | 'done'): string {
    return this.points().map((p) => `${this.x(p.i)},${this.y(p[key])}`).join(' ');
  }

  /**
   * X of a day index.
   * @param i Day index in the sprint.
   */
  private x(i: number): number {
    const n = Math.max(1, this.data().days.length - 1);
    return PAD.l + (i / n) * (W - PAD.l - PAD.r);
  }

  /**
   * Y of a value.
   * @param v Work amount.
   */
  protected y(v: number): number {
    return PAD.t + (1 - v / this.max()) * (H - PAD.t - PAD.b);
  }
}
