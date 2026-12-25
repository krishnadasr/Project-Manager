import { CdkDrag, CdkDragDrop, CdkDropList, CdkDropListGroup } from '@angular/cdk/drag-drop';
import { ChangeDetectionStrategy, Component, computed, input, output, signal } from '@angular/core';
import { Button } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { Milestone } from '../milestones/milestones.api';
import { TicketRow } from '../tickets/tickets.api';

/**
 * A local date as yyyy-MM-dd (no UTC shift: due dates are plain dates).
 * @param d The date.
 */
export function iso(d: Date): string {
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}

/**
 * Monday of the week of d.
 * @param d The date.
 */
function monday(d: Date): Date {
  return new Date(d.getFullYear(), d.getMonth(), d.getDate() - ((d.getDay() + 6) % 7));
}

/**
 * Calendar view (FR-5.3, canvas Calendar): month or week, tickets on their due date, milestones as markers, drag a ticket to another day to
 * change its due date (only with ticket.edit; the server checks again and a refused move snaps back). Phones get an agenda list.
 */
@Component({
  selector: 'app-ticket-calendar',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CdkDrag, CdkDropList, CdkDropListGroup, Button, Icon],
  styles: `
    .head { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; margin-bottom: 10px; }
    .head h2 { margin: 0; font-size: 16px; min-width: 130px; text-align: center; } .head .seg { margin-left: auto; }
    .grid { display: grid; grid-template-columns: repeat(7, minmax(0, 1fr)); gap: 4px; }
    .dow { font-size: 12px; color: var(--mut); padding: 0 6px; }
    .day { min-height: 104px; padding: 6px; display: flex; flex-direction: column; gap: 4px; border-radius: var(--radius-field); }
    .week .day { min-height: 320px; }
    .day.out { opacity: .55; }
    .day.today .n { color: var(--pri); font-weight: 700; }
    .n { font-size: 12px; }
    .chip { display: block; width: 100%; text-align: left; font: 12px var(--font); padding: 4px 6px; border-radius: 6px; border: 1px solid var(--line); background: var(--field); color: var(--ink); cursor: pointer; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; min-height: 28px; }
    .chip.blocked { border-color: var(--block); }
    .ms { font-size: 11px; font-weight: 600; color: var(--sand-ink); display: block; padding-left: 2px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .ms::before { content: ''; width: 8px; height: 8px; transform: rotate(45deg); background: var(--sand); display: inline-block; margin-right: 5px; }
    .agenda .dayrow { padding: 10px 0; border-bottom: 1px solid var(--line); display: flex; flex-direction: column; gap: 6px; }
  `,
  template: `
    <div class="head">
      <button appButton="icon" type="button" [attr.aria-label]="mode() === 'month' ? 'Previous month' : 'Previous week'" (click)="step(-1)"><app-icon name="chevronDown" [size]="16" style="transform:rotate(90deg)" /></button>
      <h2>{{ title() }}</h2>
      <button appButton="icon" type="button" [attr.aria-label]="mode() === 'month' ? 'Next month' : 'Next week'" (click)="step(1)"><app-icon name="chevronRight" [size]="16" /></button>
      <button appButton type="button" (click)="cursor.set(today)">Today</button>
      @if (!narrow()) {
        <div class="seg glass" role="tablist" aria-label="Calendar range">
          <button type="button" role="tab" [attr.aria-selected]="mode() === 'month'" (click)="mode.set('month')">Month</button>
          <button type="button" role="tab" [attr.aria-selected]="mode() === 'week'" (click)="mode.set('week')">Week</button>
        </div>
      }
    </div>

    @if (narrow()) {
      <section class="box agenda" style="padding:4px 14px" aria-label="Agenda">
        @for (d of agenda(); track d.iso) {
          <div class="dayrow">
            <b class="small">{{ d.label }}</b>
            @for (m of d.milestones; track m.id) { <span class="ms">{{ m.name }}</span> }
            @for (t of d.tickets; track t.id) { <button type="button" class="chip" [class.blocked]="!!t.blockedReason" (click)="opened.emit(t)">{{ t.key }} · {{ t.title }}</button> }
          </div>
        } @empty {
          <div class="mut" style="padding:14px 0">Nothing due this month.</div>
        }
      </section>
    } @else {
      <div class="grid" aria-hidden="true">
        @for (d of dows; track d) { <div class="dow">{{ d }}</div> }
      </div>
      <div class="grid" [class.week]="mode() === 'week'" cdkDropListGroup>
        @for (d of days(); track d.iso) {
          <section class="box day" [class.out]="!d.inMonth" [class.today]="d.iso === todayIso" [attr.aria-label]="d.label"
            cdkDropList [cdkDropListData]="d.iso" [cdkDropListDisabled]="!canEdit()" (cdkDropListDropped)="drop($event)">
            <span class="n num">{{ d.day }}</span>
            @for (m of d.milestones; track m.id) { <span class="ms" [title]="m.name">{{ m.name }}</span> }
            @for (t of d.tickets; track t.id) {
              <button type="button" class="chip" cdkDrag [cdkDragData]="t" [cdkDragDisabled]="!canEdit()" [class.blocked]="!!t.blockedReason"
                [title]="t.key + ' ' + t.title" (click)="opened.emit(t)">{{ t.key }} · {{ t.title }}</button>
            }
          </section>
        }
      </div>
      <div class="mut small" style="margin-top:8px">{{ canEdit() ? 'Drag a ticket to another day to change its due date.' : 'Tickets appear on their due date.' }}{{ undated() ? ' ' + undated() + (undated() === 1 ? ' shown ticket has' : ' shown tickets have') + ' no due date.' : '' }}</div>
    }
  `,
})
export class TicketCalendar {
  readonly rows = input.required<TicketRow[]>();
  readonly milestones = input<Milestone[]>([]);
  readonly canEdit = input(false);
  readonly narrow = input(false);
  readonly moved = output<{ ticket: TicketRow; dueDate: string }>();
  readonly opened = output<TicketRow>();

  protected readonly today = new Date();
  protected readonly todayIso = iso(this.today);
  protected readonly dows = ['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun'];
  protected readonly mode = signal<'month' | 'week'>('month');
  protected readonly cursor = signal(new Date());

  private readonly byDay = computed(() => {
    const map = new Map<string, TicketRow[]>();
    for (const t of this.rows()) if (t.dueDate) map.set(t.dueDate, [...(map.get(t.dueDate) ?? []), t]);
    return map;
  });
  protected readonly undated = computed(() => this.rows().filter((t) => !t.dueDate).length);

  protected readonly title = computed(() => {
    const c = this.cursor();
    if (this.mode() === 'month' || this.narrow()) return c.toLocaleDateString('en-GB', { month: 'long', year: 'numeric' });
    const m = monday(c);
    return `Week of ${m.toLocaleDateString('en-GB', { day: 'numeric', month: 'short', year: 'numeric' })}`;
  });

  protected readonly days = computed(() => {
    const c = this.cursor();
    const start = this.mode() === 'week' ? monday(c) : monday(new Date(c.getFullYear(), c.getMonth(), 1));
    return Array.from({ length: this.mode() === 'week' ? 7 : 42 }, (_, i) => this.cell(new Date(start.getFullYear(), start.getMonth(), start.getDate() + i), c.getMonth()));
  });

  protected readonly agenda = computed(() => {
    const c = this.cursor();
    const last = new Date(c.getFullYear(), c.getMonth() + 1, 0).getDate();
    return Array.from({ length: last }, (_, i) => this.cell(new Date(c.getFullYear(), c.getMonth(), i + 1), c.getMonth())).filter((d) => d.tickets.length || d.milestones.length);
  });

  /**
   * Moves a month or a week.
   * @param by -1 or 1.
   */
  protected step(by: number): void {
    const c = this.cursor();
    this.cursor.set(this.mode() === 'week' && !this.narrow() ? new Date(c.getFullYear(), c.getMonth(), c.getDate() + 7 * by) : new Date(c.getFullYear(), c.getMonth() + by, 1));
  }

  /**
   * A ticket dropped on a day.
   * @param e The drop.
   */
  protected drop(e: CdkDragDrop<string, string, TicketRow>): void {
    const t = e.item.data;
    if (e.container.data !== t.dueDate) this.moved.emit({ ticket: t, dueDate: e.container.data });
  }

  private cell(d: Date, month: number) {
    const key = iso(d);
    return {
      iso: key, day: d.getDate(), inMonth: d.getMonth() === month,
      label: d.toLocaleDateString('en-GB', { weekday: 'long', day: 'numeric', month: 'long' }),
      tickets: this.byDay().get(key) ?? [],
      milestones: this.milestones().filter((m) => m.targetDate === key),
    };
  }
}
