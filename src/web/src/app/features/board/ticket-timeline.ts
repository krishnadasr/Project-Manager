import { ChangeDetectionStrategy, Component, computed, input, output, signal } from '@angular/core';
import { SprintSummary } from '../backlog/sprints.api';
import { Milestone } from '../milestones/milestones.api';
import { TicketRow } from '../tickets/tickets.api';
import { iso } from './ticket-calendar';

const ROW = 34;
const HEAD = 30;
const DAY = 86_400_000;

/** One timeline row. */
interface Bar {
  t: TicketRow;
  depth: number;
  /** Day offsets from the range start; start === end for a point. */
  from: number;
  to: number;
  point: boolean;
  rolledUp: boolean;
}

/**
 * Days between two yyyy-MM-dd dates.
 * @param a Earlier.
 * @param b Later.
 */
function days(a: string, b: string): number {
  return Math.round((Date.parse(b + 'T00:00:00Z') - Date.parse(a + 'T00:00:00Z')) / DAY);
}

/**
 * Timeline, Gantt-lite (FR-5.3, canvas Timeline). Bars run from the start date (else the sprint start) to the due date; a ticket with only a
 * due date is a point. Epics roll up their children, milestones are diamonds, "blocked by" links are arrows. Read-only: no drag (later).
 */
@Component({
  selector: 'app-ticket-timeline',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: `
    .head { display: flex; align-items: center; gap: 8px; margin-bottom: 10px; }
    .tl { display: grid; grid-template-columns: 240px minmax(0, 1fr); }
    .labels { border-right: 1px solid var(--line); }
    .row-label { height: 34px; display: flex; align-items: center; gap: 6px; padding-right: 8px; overflow: hidden; white-space: nowrap; }
    .row-label button { border: 0; background: none; color: var(--ink); font: 13px var(--font); text-align: left; overflow: hidden; text-overflow: ellipsis; cursor: pointer; padding: 0; min-height: 32px; }
    .scroll { overflow-x: auto; }
    .canvas { position: relative; }
    .tick { position: absolute; top: 0; height: 30px; font-size: 11px; color: var(--mut); border-left: 1px solid var(--line); padding-left: 4px; white-space: nowrap; }
    .grid-line { position: absolute; top: 30px; bottom: 0; border-left: 1px dashed var(--line); }
    .today { position: absolute; top: 0; bottom: 0; border-left: 2px solid var(--pri); }
    .bar { position: absolute; height: 20px; border-radius: 6px; background: var(--pri); opacity: .85; border: 0; padding: 0; cursor: pointer; }
    .bar.epic { background: var(--sand); }
    .bar.blocked { background: var(--block); }
    .bar.point { width: 12px !important; height: 12px; margin-top: 4px; border-radius: 50%; }
    .diamond { position: absolute; top: 17px; width: 12px; height: 12px; transform: rotate(45deg); background: var(--sand); }
    svg { position: absolute; inset: 0; pointer-events: none; overflow: visible; }
    .legend { display: flex; flex-wrap: wrap; gap: 14px; margin-top: 8px; }
  `,
  template: `
    <div class="head">
      <div class="seg glass" role="tablist" aria-label="Timeline scale">
        <button type="button" role="tab" [attr.aria-selected]="scale() === 'weeks'" (click)="scale.set('weeks')">Weeks</button>
        <button type="button" role="tab" [attr.aria-selected]="scale() === 'months'" (click)="scale.set('months')">Months</button>
      </div>
      @if (undated()) { <span class="mut small">{{ undated() === 1 ? '1 ticket has' : undated() + ' tickets have' }} no dates and {{ undated() === 1 ? 'is' : 'are' }} not shown.</span> }
    </div>
    @if (bars().length) {
      <section class="box tl" style="padding:10px">
        <div class="labels" role="list" aria-label="Tickets">
          <div style="height:30px"></div>
          @for (b of bars(); track b.t.id) {
            <div class="row-label" role="listitem" [style.padding-left.px]="b.depth * 16">
              <span class="mut small num">{{ b.t.key }}</span>
              <button type="button" (click)="opened.emit(b.t)" [attr.aria-label]="b.t.key + ' ' + b.t.title + ', ' + describe(b)">{{ b.t.title }}</button>
            </div>
          }
        </div>
        <div class="scroll">
          <div class="canvas" [style.width.px]="width()" [style.height.px]="height()" aria-hidden="true">
            @for (k of ticks(); track k.x) {
              <div class="tick" [style.left.px]="k.x">{{ k.label }}</div>
              <div class="grid-line" [style.left.px]="k.x"></div>
            }
            @if (todayX() !== null) { <div class="today" [style.left.px]="todayX()"></div> }
            @for (m of diamonds(); track m.id) { <div class="diamond" [style.left.px]="m.x - 6" [title]="m.name"></div><div class="grid-line" [style.left.px]="m.x" style="border-color:var(--sand)"></div> }
            @for (b of bars(); track b.t.id; let i = $index) {
              <button type="button" tabindex="-1" class="bar" [class.epic]="b.t.type === 'Epic'" [class.blocked]="!!b.t.blockedReason" [class.point]="b.point"
                [style.left.px]="b.from * dayW() - (b.point ? 6 : 0)" [style.width.px]="(b.to - b.from + 1) * dayW()" [style.top.px]="30 + i * 34 + 7"
                [title]="b.t.key + ' ' + b.t.title" (click)="opened.emit(b.t)"></button>
            }
            <svg [attr.width]="width()" [attr.height]="height()">
              <defs><marker id="tl-arrow" viewBox="0 0 8 8" refX="7" refY="4" markerWidth="7" markerHeight="7" orient="auto"><path d="M0,0 L8,4 L0,8 z" fill="var(--block)" /></marker></defs>
              @for (a of arrows(); track a.id) {
                <path [attr.d]="a.d" fill="none" stroke="var(--block)" stroke-width="1.5" marker-end="url(#tl-arrow)" />
              }
            </svg>
          </div>
        </div>
      </section>
      <div class="legend mut small"><span>Bars: start → due</span><span>Dot: due date only</span><span>Sand: epic (from its children)</span><span>Arrow: blocked by</span><span>Diamond: milestone</span></div>
    } @else {
      <section class="box mut" style="padding:20px">No ticket here has a start or due date yet. Give tickets dates to see them on the timeline.</section>
    }
  `,
})
export class TicketTimeline {
  readonly rows = input.required<TicketRow[]>();
  /** All of the project's tickets (epics roll up children that the filter hides). */
  readonly all = input<TicketRow[]>([]);
  readonly milestones = input<Milestone[]>([]);
  readonly sprints = input<SprintSummary[]>([]);
  readonly opened = output<TicketRow>();

  protected readonly scale = signal<'weeks' | 'months'>('weeks');
  protected readonly dayW = computed(() => (this.scale() === 'weeks' ? 22 : 5));

  /** Start and end date of each ticket; epics from their children. */
  private readonly dates = computed(() => {
    const sprintStart = new Map(this.sprints().map((s) => [s.id, s.startDate]));
    const own = (t: TicketRow) => ({ start: t.startDate ?? (t.sprintId ? (sprintStart.get(t.sprintId) ?? null) : null), end: t.dueDate });
    const result = new Map<string, { start: string | null; end: string | null; rolledUp: boolean }>();
    for (const t of this.all()) result.set(t.id, { ...own(t), rolledUp: false });
    for (const epic of this.all().filter((t) => t.type === 'Epic')) {
      const kids = this.all().filter((c) => c.parentId === epic.id).map((c) => result.get(c.id)!);
      const all = kids.flatMap((k) => [k.start, k.end]).filter((d): d is string => !!d).sort();
      if (all.length) result.set(epic.id, { start: all[0], end: all[all.length - 1], rolledUp: true });
    }
    return result;
  });

  /** The first day shown. */
  private readonly origin = computed(() => {
    const ds = [...this.rows().flatMap((t) => [this.dates().get(t.id)?.start, this.dates().get(t.id)?.end]), ...this.milestones().map((m) => m.targetDate)]
      .filter((d): d is string => !!d).sort();
    if (!ds.length) return null;
    const d = new Date(ds[0] + 'T00:00:00');
    d.setDate(d.getDate() - 3 - ((d.getDay() + 6) % 7)); // a Monday before the first date
    return { start: iso(d), last: ds[ds.length - 1] };
  });

  protected readonly bars = computed<Bar[]>(() => {
    const o = this.origin();
    if (!o) return [];
    const shown = new Set(this.rows().map((t) => t.id));
    const byId = new Map(this.rows().map((t) => [t.id, t]));
    // Epics first, each followed by its shown children; then the rest.
    const ordered: { t: TicketRow; depth: number }[] = [];
    for (const e of this.rows().filter((t) => t.type === 'Epic')) {
      ordered.push({ t: e, depth: 0 });
      for (const c of this.rows().filter((t) => t.parentId === e.id)) ordered.push({ t: c, depth: 1 });
    }
    for (const t of this.rows()) if (!ordered.some((x) => x.t.id === t.id) && !(t.parentId && byId.get(t.parentId)?.type === 'Epic' && shown.has(t.parentId))) ordered.push({ t, depth: 0 });
    return ordered.flatMap(({ t, depth }) => {
      const d = this.dates().get(t.id);
      if (!d || (!d.start && !d.end)) return [];
      const [s, e] = [d.start ?? d.end!, d.end ?? d.start!];
      const point = !d.start || !d.end || s === e;
      return [{ t, depth, from: days(o.start, point ? (d.end ?? s) : s), to: days(o.start, point ? (d.end ?? s) : e < s ? s : e), point, rolledUp: d.rolledUp }];
    });
  });

  protected readonly undated = computed(() => this.rows().length - this.bars().length);
  private readonly span = computed(() => (this.origin() ? days(this.origin()!.start, this.origin()!.last) + 21 : 0));
  protected readonly width = computed(() => this.span() * this.dayW());
  protected readonly height = computed(() => HEAD + this.bars().length * ROW);

  protected readonly ticks = computed(() => {
    const o = this.origin();
    if (!o) return [];
    const out: { x: number; label: string }[] = [];
    for (let i = 0; i < this.span(); i++) {
      const d = new Date(Date.parse(o.start + 'T00:00:00') + i * DAY);
      const weekly = this.scale() === 'weeks' ? d.getDay() === 1 : d.getDate() === 1;
      if (weekly) out.push({ x: i * this.dayW(), label: d.toLocaleDateString('en-GB', this.scale() === 'weeks' ? { day: 'numeric', month: 'short' } : { month: 'short', year: '2-digit' }) });
    }
    return out;
  });

  protected readonly todayX = computed(() => {
    const o = this.origin();
    const x = o ? days(o.start, iso(new Date())) : -1;
    return x >= 0 && x <= this.span() ? x * this.dayW() : null;
  });

  protected readonly diamonds = computed(() => {
    const o = this.origin();
    return o ? this.milestones().filter((m) => m.targetDate).map((m) => ({ id: m.id, name: m.name, x: days(o.start, m.targetDate!) * this.dayW() })) : [];
  });

  /** "Blocked by" arrows: from the end of the blocker's bar to the start of the blocked one (both must be shown). */
  protected readonly arrows = computed(() => {
    const index = new Map(this.bars().map((b, i) => [b.t.id, i]));
    const w = this.dayW();
    return this.bars().flatMap((b, i) => {
      const j = b.t.blockedByTicketId ? index.get(b.t.blockedByTicketId) : undefined;
      if (j === undefined) return [];
      const from = this.bars()[j];
      const [x1, y1, x2, y2] = [(from.to + 1) * w, HEAD + j * ROW + 17, b.from * w - 2, HEAD + i * ROW + 17];
      const mid = Math.max(x1 + 8, (x1 + x2) / 2);
      return [{ id: `${from.t.id}-${b.t.id}`, d: `M${x1},${y1} H${mid} V${y2} H${x2}` }];
    });
  });

  /**
   * Screen-reader text for a bar.
   * @param b The bar.
   */
  protected describe(b: Bar): string {
    const d = this.dates().get(b.t.id)!;
    return b.point ? `due ${d.end ?? d.start}` : `${d.start} to ${d.end}${b.rolledUp ? ', from its children' : ''}`;
  }
}
