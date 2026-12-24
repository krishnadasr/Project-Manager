import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, input, signal } from '@angular/core';
import { FlowView } from './insights.api';

/** Chart box in SVG units (scales to its container). */
const W = 560;
const H = 200;
const PAD = { l: 34, r: 8, t: 10, b: 24 };
/** Bottom to top; the colours are the ones the project cards use for the same three groups. */
const SERIES = [
  { key: 'done', label: 'Done', color: 'var(--pri)' },
  { key: 'inProgress', label: 'In progress', color: 'var(--sand)' },
  { key: 'toDo', label: 'To do', color: 'var(--track)' },
] as const;

/** Cumulative flow (canvas Deep dive, FR-8.3): tickets per group at the end of each day, stacked. */
@Component({
  selector: 'app-flow-chart',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe],
  styles: `
    :host { display: block; }
    .plot { position: relative; }
    svg { width: 100%; height: auto; display: block; }
    .grid { stroke: var(--line); }
    .cross { stroke: var(--mut); }
    .axis { fill: var(--mut); font-size: 11px; }
    @media (max-width: 640px) { .axis { font-size: 20px; } } /* the drawing is scaled down to about half */
    path { stroke: var(--bg); stroke-width: 1.5; }
    .legend { display: flex; gap: 14px; margin-bottom: 6px; }
    .legend span { display: inline-flex; align-items: center; gap: 6px; }
    .legend i { width: 10px; height: 10px; border-radius: 3px; border: 1px solid var(--line); }
    .tip { position: absolute; top: 0; pointer-events: none; transform: translateX(-50%); background: var(--bg); border: 1px solid var(--line); border-radius: var(--radius-field); padding: 6px 10px; box-shadow: var(--shadow); font-size: 12px; white-space: nowrap; }
    summary { cursor: pointer; color: var(--link); min-height: 28px; }
    .scroll { max-height: 240px; overflow: auto; }
  `,
  template: `
    @if (days().length > 1) {
      <div class="legend small mut">@for (s of legend; track s.key) { <span><i [style.background]="s.color"></i>{{ s.label }}</span> }</div>
      <div class="plot">
        <svg [attr.viewBox]="'0 0 ' + w + ' ' + h" role="img" [attr.aria-label]="summary()" (pointermove)="hover($event)" (pointerleave)="at.set(null)">
          @for (a of areas(); track a.key) { <path [attr.d]="a.d" [style.fill]="a.color" /> }
          @for (t of ticks(); track t.v) {
            <line class="grid" [attr.x1]="pad.l" [attr.x2]="w - pad.r" [attr.y1]="t.y" [attr.y2]="t.y" />
            <text class="axis" [attr.x]="pad.l - 6" [attr.y]="t.y + 4" text-anchor="end">{{ t.v }}</text>
          }
          <text class="axis" [attr.x]="pad.l" [attr.y]="h - 6">{{ days()[0].day | date: 'd MMM' }}</text>
          <text class="axis" [attr.x]="w - pad.r" [attr.y]="h - 6" text-anchor="end">{{ days().at(-1)!.day | date: 'd MMM' }}</text>
          @if (at() !== null) { <line class="cross" [attr.x1]="x(at()!)" [attr.x2]="x(at()!)" [attr.y1]="pad.t" [attr.y2]="h - pad.b" /> }
        </svg>
        @if (at() !== null) {
          @let d = days()[at()!];
          <div class="tip" [style.left.%]="tipLeft()"><b>{{ d.day | date: 'd MMM' }}</b><br />To do {{ d.toDo }} · In progress {{ d.inProgress }} · Done {{ d.done }}</div>
        }
      </div>
      <details class="small">
        <summary>Show as a table</summary>
        <div class="scroll" tabindex="0" role="region" aria-label="Tickets per day">
          <table class="table keep">
            <thead><tr><th scope="col">Day</th><th scope="col">To do</th><th scope="col">In progress</th><th scope="col">Done</th></tr></thead>
            <tbody>@for (d of days(); track d.day) { <tr><td>{{ d.day | date: 'd MMM' }}</td><td class="num">{{ d.toDo }}</td><td class="num">{{ d.inProgress }}</td><td class="num">{{ d.done }}</td></tr> }</tbody>
          </table>
        </div>
      </details>
    } @else {
      <div class="mut small">The chart starts after the second day of data.</div>
    }
  `,
})
export class FlowChart {
  /** Tickets per group per day, oldest first. */
  readonly days = input.required<FlowView['days']>();
  protected readonly w = W;
  protected readonly h = H;
  protected readonly pad = PAD;
  /** Legend, top band first. */
  protected readonly legend = [...SERIES].reverse();
  /** Index of the hovered day. */
  protected readonly at = signal<number | null>(null);
  private readonly max = computed(() => Math.max(1, ...this.days().map((d) => d.toDo + d.inProgress + d.done)));
  protected readonly ticks = computed(() => [...new Set([0, Math.round(this.max() / 2), this.max()])].map((v) => ({ v, y: this.y(v) })));
  /** One closed area per group. */
  protected readonly areas = computed(() => {
    let base = this.days().map(() => 0);
    return SERIES.map((s) => {
      const top = this.days().map((d, i) => base[i] + d[s.key]);
      const point = (v: number, i: number) => `${this.x(i)},${this.y(v)}`;
      const d = `M${top.map(point).join('L')}L${base.map(point).reverse().join('L')}Z`;
      base = top;
      return { key: s.key, color: s.color, d };
    });
  });
  protected readonly summary = computed(() => {
    const d = this.days().at(-1);
    return d ? `Cumulative flow. Latest day: ${d.toDo} to do, ${d.inProgress} in progress, ${d.done} done. The table below has every day.` : '';
  });
  /** Tooltip position in percent, kept inside the card. */
  protected readonly tipLeft = computed(() => Math.min(72, Math.max(28, (this.x(this.at() ?? 0) / W) * 100)));

  /**
   * X of a day.
   * @param i Its index.
   */
  protected x(i: number): number {
    return PAD.l + (i / Math.max(1, this.days().length - 1)) * (W - PAD.l - PAD.r);
  }

  /**
   * Picks the day under the pointer.
   * @param e The pointer.
   */
  protected hover(e: PointerEvent): void {
    const box = (e.currentTarget as Element).getBoundingClientRect();
    const share = (((e.clientX - box.left) / box.width) * W - PAD.l) / (W - PAD.l - PAD.r);
    this.at.set(Math.min(this.days().length - 1, Math.max(0, Math.round(share * (this.days().length - 1)))));
  }

  /**
   * Y of a number of tickets.
   * @param v Tickets.
   */
  private y(v: number): number {
    return H - PAD.b - (v / this.max()) * (H - PAD.t - PAD.b);
  }
}
