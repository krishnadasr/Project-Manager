import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, input, signal } from '@angular/core';
import { ActiveSprint } from './sprints.api';

/** Chart box in SVG units (scales to its container). */
const W = 560;
const H = 180;
const PAD = { l: 34, r: 56, t: 10, b: 24 };

/**
 * Burndown of the active sprint: ideal line (dashed, context) across working days, actual remaining (series colour) per day.
 * Lines are named at their ends; hover or focus shows every value for a day; a hidden table carries the same numbers.
 */
@Component({
  selector: 'app-burndown',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe],
  styles: `
    :host { display: block; position: relative; max-width: 760px; } /* wider, the chart text outgrows the page text */
    svg { width: 100%; height: auto; display: block; overflow: visible; }
    .grid { stroke: var(--line); stroke-width: 1; }
    .off { fill: var(--line); opacity: .35; }
    .axis { fill: var(--mut); font-size: 11px; }
    .ideal { fill: none; stroke: var(--mut); stroke-width: 1.5; stroke-dasharray: 5 4; }
    .actual { fill: none; stroke: var(--chart-1); stroke-width: 2; stroke-linejoin: round; stroke-linecap: round; }
    .dot { fill: var(--chart-1); stroke: var(--card); stroke-width: 2; }
    .end { font-size: 11px; fill: var(--ink); }
    .hair { stroke: var(--mut); stroke-width: 1; }
    .hit { fill: transparent; cursor: crosshair; outline: none; }
    .hit:focus-visible { fill: var(--pri-soft); }
    .tip { position: absolute; top: 0; pointer-events: none; transform: translateX(-50%); background: var(--card); border: 1px solid var(--line);
      border-radius: 8px; padding: 6px 8px; font-size: 12px; box-shadow: var(--shadow); white-space: nowrap; }
    .tip b { font-variant-numeric: tabular-nums; }
    .key { display: inline-block; width: 12px; height: 0; border-top: 2px solid var(--chart-1); vertical-align: middle; margin-right: 4px; }
    .key.i { border-top: 2px dashed var(--mut); }
  `,
  template: `
    @let d = data();
    <svg [attr.viewBox]="'0 0 ' + w + ' ' + h" role="group" [attr.aria-label]="summary()">
      @for (x of offDays(); track x) {
        <rect class="off" [attr.x]="x - step() / 2" [attr.y]="pad.t" [attr.width]="step()" [attr.height]="plotH" />
      }
      @for (t of ticks(); track t.v) {
        <line class="grid" [attr.x1]="pad.l" [attr.x2]="w - pad.r" [attr.y1]="t.y" [attr.y2]="t.y" />
        <text class="axis" [attr.x]="pad.l - 6" [attr.y]="t.y + 4" text-anchor="end">{{ t.v }}</text>
      }
      <text class="axis" [attr.x]="pad.l" [attr.y]="h - 6">{{ d.startDate | date: 'd MMM' }}</text>
      <text class="axis" [attr.x]="w - pad.r" [attr.y]="h - 6" text-anchor="end">{{ d.endDate | date: 'd MMM' }}</text>
      <polyline class="ideal" [attr.points]="idealPts()" />
      <polyline class="actual" [attr.points]="actualPts()" />
      @if (lastActual(); as la) {
        <circle class="dot" [attr.cx]="la.x" [attr.cy]="la.y" r="4" />
        <text class="end" [attr.x]="la.x + 8" [attr.y]="la.y + 4">Actual</text>
      }
      <text class="end" [attr.x]="w - pad.r + 6" [attr.y]="y(0) + 4" style="fill:var(--mut)">Ideal</text>
      @if (hover() !== null) {
        <line class="hair" [attr.x1]="x(hover()!)" [attr.x2]="x(hover()!)" [attr.y1]="pad.t" [attr.y2]="pad.t + plotH" />
      }
      @for (p of d.days; track p.date; let i = $index) {
        <rect class="hit" role="img" [attr.x]="x(i) - step() / 2" [attr.y]="pad.t" [attr.width]="step()" [attr.height]="plotH" tabindex="0"
          [attr.aria-label]="(p.date | date: 'EEE d MMM') + ': ideal ' + p.ideal + (p.actual === null ? '' : ', actual ' + p.actual)"
          (pointerenter)="hover.set(i)" (focus)="hover.set(i)" (pointerleave)="hover.set(null)" (blur)="hover.set(null)" />
      }
    </svg>
    @if (hover() !== null) {
      @let p = d.days[hover()!];
      <div class="tip" [style.left.%]="(x(hover()!) / w) * 100" aria-hidden="true">
        <div class="mut">{{ p.date | date: 'EEE d MMM' }}{{ p.working ? '' : ' · day off' }}</div>
        @if (p.actual !== null) {
          <div><span class="key"></span><b>{{ p.actual }}</b> actual</div>
        }
        <div><span class="key i"></span><b>{{ p.ideal }}</b> ideal</div>
      </div>
    }
    <table class="sr-only">
      <caption>Burndown of {{ d.name }}, {{ d.unit }} remaining per day</caption>
      <thead><tr><th>Day</th><th>Ideal</th><th>Actual</th></tr></thead>
      <tbody>
        @for (p of d.days; track p.date) {
          <tr><td>{{ p.date | date: 'd MMM' }}</td><td>{{ p.ideal }}</td><td>{{ p.actual ?? '–' }}</td></tr>
        }
      </tbody>
    </table>
  `,
})
export class Burndown {
  /** The active sprint with its days. */
  readonly data = input.required<ActiveSprint>();
  /** Chart width, for the template. */
  protected readonly w = W;
  /** Chart height, for the template. */
  protected readonly h = H;
  /** Padding, for the template. */
  protected readonly pad = PAD;
  /** Plot height. */
  protected readonly plotH = H - PAD.t - PAD.b;
  /** Day under the pointer or focus; null when none. */
  protected readonly hover = signal<number | null>(null);

  /** Highest value on the y axis (at least 1). */
  private readonly max = computed(() => Math.max(1, this.data().committed, ...this.data().days.map((d) => d.actual ?? 0)));
  /** Horizontal distance between days. */
  protected readonly step = computed(() => (W - PAD.l - PAD.r) / Math.max(1, this.data().days.length - 1));

  /**
   * X of a day.
   * @param i Day index.
   */
  protected x(i: number): number {
    return PAD.l + i * this.step();
  }

  /**
   * Y of a value.
   * @param v Remaining work.
   */
  protected y(v: number): number {
    return PAD.t + this.plotH - (v / this.max()) * this.plotH;
  }

  /** Ideal line, starting from the committed total before day 1. */
  protected readonly idealPts = computed(() =>
    this.data()
      .days.map((d, i) => `${this.x(i)},${this.y(d.ideal)}`)
      .join(' '),
  );
  /** Actual line up to today. */
  protected readonly actualPts = computed(() =>
    this.data()
      .days.map((d, i) => (d.actual === null ? null : `${this.x(i)},${this.y(d.actual)}`))
      .filter((p) => p !== null)
      .join(' '),
  );
  /** Today's point (end of the actual line). */
  protected readonly lastActual = computed(() => {
    const days = this.data().days;
    const i = days.map((d) => d.actual !== null).lastIndexOf(true);
    return i < 0 ? null : { x: this.x(i), y: this.y(days[i].actual!) };
  });
  /** X of each non-working day (shaded). */
  protected readonly offDays = computed(() =>
    this.data()
      .days.map((d, i) => (d.working ? null : this.x(i)))
      .filter((x): x is number => x !== null),
  );
  /** Y-axis ticks: 0, half and max. */
  protected readonly ticks = computed(() => [0, Math.round(this.max() / 2), Math.round(this.max())].map((v) => ({ v, y: this.y(v) })));
  /** Accessible summary of the chart. */
  protected readonly summary = computed(() => {
    const d = this.data();
    return `Burndown of ${d.name}: ${d.remaining} of ${d.committed} ${d.unit} remaining, ${d.workingDaysLeft} working days left.`;
  });
}
