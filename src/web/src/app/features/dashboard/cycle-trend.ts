import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, input, output, signal } from '@angular/core';
import { Params, RouterLink } from '@angular/router';
import { CycleTrend } from './insights.api';

/** Chart box in SVG units (scales to its container). */
const W = 640;
const H = 220;
const PAD = { l: 34, r: 12, t: 18, b: 24 };
const DAY = 86_400_000;

/**
 * Adds days to a date.
 * @param day yyyy-mm-dd.
 * @param n Days to add.
 */
function addDays(day: string, n: number): string {
  return new Date(Date.parse(day) + n * DAY).toISOString().slice(0, 10);
}

/** Cycle-time trend (FR-8.3): every finished ticket as a dot, the weekly median and 85th percentile as lines; the table has the numbers and the links. */
@Component({
  selector: 'app-cycle-trend',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, RouterLink],
  styles: `
    :host { display: block; }
    svg { width: 100%; height: auto; display: block; overflow: visible; }
    .grid { stroke: var(--line); }
    .axis { fill: var(--mut); font-size: 11px; }
    @media (max-width: 640px) { .axis { font-size: 20px; } } /* the drawing is scaled down to about half */
    .dot { fill: var(--chart-1); opacity: 0.35; cursor: pointer; }
    .dot:hover { opacity: 1; stroke: var(--bg); stroke-width: 2; }
    .median { fill: none; stroke: var(--chart-1); stroke-width: 2; stroke-linejoin: round; }
    .m { fill: var(--chart-1); }
    .p85 { fill: none; stroke: var(--mut); stroke-width: 1.5; stroke-dasharray: 5 4; }
    .p { fill: var(--mut); }
    .hit { fill: transparent; }
    .hit:hover { fill: var(--pri-soft); }
    .plot { position: relative; }
    .legend { display: flex; gap: 14px; flex-wrap: wrap; margin-bottom: 6px; }
    .legend span { display: inline-flex; align-items: center; gap: 6px; }
    .legend svg { width: 18px; height: 10px; }
    .tip { position: absolute; z-index: 2; pointer-events: none; transform: translate(-50%, calc(-100% - 8px)); background: var(--bg); border: 1px solid var(--line); border-radius: var(--radius-field); padding: 6px 10px; box-shadow: var(--shadow); max-width: 240px; font-size: 12px; }
    summary { cursor: pointer; color: var(--link); min-height: 28px; display: list-item; }
  `,
  template: `
    @let d = data();
    @if (d.dots.length) {
      <div class="legend small mut">
        <span><svg viewBox="0 0 18 10" aria-hidden="true"><path class="median" d="M0 5h18" /></svg>Median</span>
        <span><svg viewBox="0 0 18 10" aria-hidden="true"><path class="p85" d="M0 5h18" /></svg>85th percentile</span>
        <span><svg viewBox="0 0 18 10" aria-hidden="true"><circle class="dot" cx="9" cy="5" r="4" /></svg>One ticket</span>
      </div>
      <div class="plot">
      <svg [attr.viewBox]="'0 0 ' + w + ' ' + h" role="img" [attr.aria-label]="summary()" (pointerleave)="tip.set(null)">
        @for (t of ticks(); track t.v) {
          <line class="grid" [attr.x1]="pad.l" [attr.x2]="w - pad.r" [attr.y1]="t.y" [attr.y2]="t.y" />
          <text class="axis" [attr.x]="pad.l - 6" [attr.y]="t.y + 4" text-anchor="end">{{ t.v }}</text>
        }
        @for (k of weeks(); track k.week) {
          <rect class="hit" [attr.x]="k.x - step / 2" [attr.y]="pad.t" [attr.width]="step" [attr.height]="h - pad.t - pad.b" (pointerenter)="tip.set({ x: k.x, y: k.top, title: 'Week of ' + short(k.week), text: k.text })" />
          @if ($index % 3 === 0) { <text class="axis" [attr.x]="k.x" [attr.y]="h - 6" text-anchor="middle">{{ k.week | date: 'd MMM' }}</text> }
        }
        @for (o of dots(); track $index) {
          <circle class="dot" [attr.cx]="o.x" [attr.cy]="o.y" r="4" (pointerenter)="tip.set({ x: o.x, y: o.y, title: o.key + ' ' + o.title, text: o.days + ' days, done ' + short(o.day) })" (click)="open.emit(o.key)" />
        }
        <polyline class="p85" [attr.points]="line('p85')" />
        <polyline class="median" [attr.points]="line('median')" />
        @for (k of weeks(); track k.week) {
          @if (k.median !== null) {
            <circle class="p" [attr.cx]="k.x" [attr.cy]="y(k.p85!)" r="2.5" pointer-events="none" />
            <circle class="m" [attr.cx]="k.x" [attr.cy]="y(k.median)" r="4" pointer-events="none" />
          }
        }
      </svg>
      @if (tip(); as t) {
        <div class="tip" [style.left.%]="clamp((t.x / w) * 100)" [style.top.%]="(t.y / h) * 100"><b>{{ t.title }}</b><div class="mut">{{ t.text }}</div></div>
      }
      </div>
      <details class="small">
        <summary>Show as a table</summary>
        <table class="table keep">
          <thead><tr><th scope="col">Week of</th><th scope="col">Tickets</th><th scope="col">Median</th><th scope="col">85th</th></tr></thead>
          <tbody>
            @for (k of weeks(); track k.week) {
              <tr>
                <td>@if (k.count) { <a routerLink="/app/dashboard/deep-dive" [queryParams]="weekLink(k.week)">{{ k.week | date: 'd MMM' }}</a> } @else { {{ k.week | date: 'd MMM' }} }</td>
                <td class="num">{{ k.count }}</td><td class="num">{{ k.median ?? '–' }}</td><td class="num">{{ k.p85 ?? '–' }}</td>
              </tr>
            }
          </tbody>
        </table>
      </details>
    } @else {
      <div class="mut small">No ticket went from In progress to Done in the last 12 weeks yet.</div>
    }
  `,
})
export class CycleTrendChart {
  /** From GET /api/insights/cycle. */
  readonly data = input.required<CycleTrend>();
  /** Dashboard filter, passed on to the Deep dive links. */
  readonly filter = input<Params>({});
  /** A ticket dot was clicked (its key). */
  readonly open = output<string>();
  protected readonly w = W;
  protected readonly h = H;
  protected readonly pad = PAD;
  /** Width of one week. */
  protected readonly step = (W - PAD.l - PAD.r) / 12;
  /** The hovered mark. */
  protected readonly tip = signal<{ x: number; y: number; title: string; text: string } | null>(null);
  /** Top of the y axis: every dot fits. */
  private readonly max = computed(() => Math.max(2, ...this.data().dots.map((d) => d.days), ...this.data().weeks.map((k) => k.p85 ?? 0)));
  /** Gridlines at 0, half and the top. */
  protected readonly ticks = computed(() => [...new Set([0, Math.round(this.max() / 2), Math.ceil(this.max())])].map((v) => ({ v, y: this.y(v) })));
  protected readonly weeks = computed(() =>
    this.data().weeks.map((k, i) => ({
      ...k,
      x: PAD.l + (i + 0.5) * this.step,
      top: this.y(k.p85 ?? 0),
      text: k.count ? `${k.count} ticket${k.count === 1 ? '' : 's'}, median ${k.median} days, 85% within ${k.p85} days` : 'No tickets finished',
    })),
  );
  protected readonly dots = computed(() => {
    const start = Date.parse(this.data().from);
    return this.data().dots.map((d) => ({ ...d, x: PAD.l + (((Date.parse(d.day) - start) / DAY + 0.5) / 7) * this.step, y: this.y(d.days) }));
  });
  /** Screen-reader summary. */
  protected readonly summary = computed(() => {
    const last = this.data().weeks.filter((k) => k.count).at(-1);
    return last ? `Cycle time per week. Latest week with finished tickets: median ${last.median} days, 85% within ${last.p85} days. The table below has every week.` : 'No data';
  });

  /**
   * Y of a number of days.
   * @param days Days.
   */
  protected y(days: number): number {
    return H - PAD.b - (days / this.max()) * (H - PAD.t - PAD.b);
  }

  /**
   * SVG points of one line; weeks without tickets are skipped.
   * @param key Median or 85th percentile.
   */
  protected line(key: 'median' | 'p85'): string {
    return this.weeks().filter((k) => k[key] !== null).map((k) => `${k.x},${this.y(k[key]!)}`).join(' ');
  }

  /**
   * "14 Dec".
   * @param day yyyy-mm-dd.
   */
  protected short(day: string): string {
    return new Date(`${day}T00:00`).toLocaleDateString('en-GB', { day: 'numeric', month: 'short' });
  }

  /**
   * Keeps the tooltip inside the card.
   * @param pct Position in percent.
   */
  protected clamp(pct: number): number {
    return Math.min(82, Math.max(18, pct));
  }

  /**
   * Deep dive link of one week's tickets.
   * @param week Its Monday.
   */
  protected weekLink(week: string): Params {
    return { ...this.filter(), metric: 'Cycle', from: week, to: addDays(week, 6), list: 1 };
  }
}

/** Lead-time distribution (FR-8.3): one column per range of days, each a link to its tickets. */
@Component({
  selector: 'app-lead-times',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink],
  styles: `
    .cols { display: grid; grid-template-columns: repeat(8, minmax(0, 1fr)); gap: 2px; height: 150px; }
    a { position: relative; display: flex; flex-direction: column; justify-content: flex-end; align-items: center; gap: 4px; color: inherit; text-decoration: none; border-radius: 6px; }
    a:hover { background: var(--pri-soft); }
    .col { width: 70%; background: var(--chart-1); border-radius: 4px 4px 0 0; }
    .lab { border-top: 1px solid var(--line); width: 100%; text-align: center; padding-top: 4px; white-space: nowrap; }
  `,
  template: `
    @let d = data();
    @if (d.leadMedian !== null) {
      <div class="small"><b class="num">{{ d.leadMedian }} days</b>&ngsp;<span class="mut">median,</span>&ngsp;<b class="num">{{ d.leadP85 }} days</b>&ngsp;<span class="mut">for 85% of tickets</span></div>
      <div class="cols" role="list" aria-label="Tickets by lead time in days">
        @for (b of d.lead; track b.from) {
          <div role="listitem" style="display:contents">
            <a routerLink="/app/dashboard/deep-dive" [queryParams]="link(b)" [title]="label(b) + ' days: ' + b.count + (b.count === 1 ? ' ticket' : ' tickets')">
              <span class="small num">{{ b.count || '' }}</span>
              <span class="sr-only">{{ b.count ? '' : 'No' }} {{ b.count === 1 ? 'ticket' : 'tickets' }} in </span>
              <span class="col" [style.height.px]="(b.count / max()) * 100"></span>
              <span class="lab small mut num">{{ label(b) }}</span>
              <span class="sr-only"> days</span>
            </a>
          </div>
        }
      </div>
      <div class="mut small">Days from created to done, tickets finished in the last 12 weeks</div>
    } @else {
      <div class="mut small">No tickets finished in the last 12 weeks yet.</div>
    }
  `,
})
export class LeadTimes {
  /** From GET /api/insights/cycle. */
  readonly data = input.required<CycleTrend>();
  /** Dashboard filter, passed on to the Deep dive links. */
  readonly filter = input<Params>({});
  /** Tallest column. */
  protected readonly max = computed(() => Math.max(1, ...this.data().lead.map((b) => b.count)));

  /**
   * "0–1", "1–2", "> 21".
   * @param b The range.
   */
  protected label(b: CycleTrend['lead'][number]): string {
    return b.to === null ? `> ${b.from}` : `${b.from}–${b.to}`;
  }

  /**
   * Deep dive link of one column.
   * @param b The range.
   */
  protected link(b: CycleTrend['lead'][number]): Params {
    return { ...this.filter(), metric: 'Lead', from: this.data().from, over: b.from, upTo: b.to, list: 1 };
  }
}
