import { CdkMenu, CdkMenuItemCheckbox, CdkMenuTrigger } from '@angular/cdk/menu';
import { ChangeDetectionStrategy, Component, computed, input, output, signal } from '@angular/core';
import { Badge } from '../../shared/ui/avatar-badge';
import { Button, Field } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { Project } from '../projects/projects.api';
import { CustomField } from '../tickets/custom-fields';
import { PRIORITIES, Person, TicketRow, typeLabel } from '../tickets/tickets.api';

/** A table column: built-in key or "cf:<fieldId>". */
interface Col {
  key: string;
  label: string;
}

const BUILT_IN: Col[] = [
  { key: 'key', label: 'Key' }, { key: 'title', label: 'Title' }, { key: 'type', label: 'Type' }, { key: 'status', label: 'Status' },
  { key: 'assignee', label: 'Assignee' }, { key: 'priority', label: 'Priority' }, { key: 'points', label: 'Points' },
  { key: 'start', label: 'Start' }, { key: 'due', label: 'Due' }, { key: 'labels', label: 'Labels' },
];
/** Columns shown when the URL names none. */
export const DEFAULT_COLS = ['key', 'title', 'status', 'assignee', 'priority', 'due'];
const WIDTHS_KEY = 'pm.table.widths';

/**
 * Table view (FR-5.3): sortable, resizable columns, a column chooser (custom fields too), inline status / assignee / priority / due date
 * (each only where the user may change it; the server checks again), and CSV of the current filter (server-filtered, permission-safe).
 */
@Component({
  selector: 'app-ticket-table',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CdkMenu, CdkMenuItemCheckbox, CdkMenuTrigger, Badge, Button, Field, Icon],
  styles: `
    .bar { display: flex; gap: 8px; justify-content: flex-end; margin-bottom: 8px; }
    .wrap { overflow-x: auto; }
    table { table-layout: fixed; min-width: 100%; width: max-content; }
    th { position: relative; }
    th .sort, .title-btn { all: unset; box-sizing: border-box; cursor: pointer; font: inherit; color: inherit; border-radius: 6px; }
    th .sort { display: flex; align-items: center; gap: 4px; width: 100%; }
    .title-btn { max-width: 100%; overflow: hidden; text-overflow: ellipsis; color: var(--link); }
    th .sort:focus-visible, .title-btn:focus-visible { outline: 2px solid var(--pri); outline-offset: 2px; }
    .grip { position: absolute; top: 0; right: -4px; width: 9px; height: 100%; cursor: col-resize; touch-action: none; z-index: 1; }
    .grip:hover, .grip:focus-visible { background: var(--pri-soft); outline: none; }
    td { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    td select, td input { max-width: 100%; }
  `,
  template: `
    <div class="bar">
      <button appButton type="button" [cdkMenuTriggerFor]="chooser"><app-icon name="sliders" [size]="16" />Columns</button>
      <a appButton [href]="csvUrl()" download><app-icon name="download" [size]="16" />Export CSV</a>
    </div>
    <ng-template #chooser>
      <div cdkMenu class="menu">
        <div class="menu-head"><b>Columns</b></div>
        @for (c of allCols(); track c.key) {
          <button cdkMenuItemCheckbox class="menu-item" type="button" [cdkMenuItemChecked]="shown().includes(c.key)" (cdkMenuItemTriggered)="toggle(c.key)">
            <app-icon [name]="shown().includes(c.key) ? 'check' : 'minus'" [size]="14" />{{ c.label }}
          </button>
        }
      </div>
    </ng-template>
    <section class="box wrap">
      <table class="table">
        <colgroup>
          @for (c of columns(); track c.key) { <col [style.width.px]="width(c.key)" /> }
        </colgroup>
        <thead>
          <tr>
            @for (c of columns(); track c.key) {
              <th [attr.aria-sort]="sort().key === c.key ? (sort().dir === 1 ? 'ascending' : 'descending') : null">
                <button type="button" class="sort" (click)="sortBy(c.key)">
                  {{ c.label }}
                  @if (sort().key === c.key) { <app-icon [name]="sort().dir === 1 ? 'chevronUp' : 'chevronDown'" [size]="14" /> }
                </button>
                <span class="grip" role="separator" aria-orientation="vertical" tabindex="0" [attr.aria-label]="'Resize ' + c.label + ' column'"
                  [attr.aria-valuenow]="width(c.key)" (pointerdown)="startResize($event, c.key)"
                  (keydown.arrowLeft)="resize(c.key, -16)" (keydown.arrowRight)="resize(c.key, 16)"></span>
              </th>
            }
          </tr>
        </thead>
        <tbody>
          @for (t of sorted(); track t.id) {
            <tr>
              @for (c of columns(); track c.key) {
                <td [attr.data-label]="c.label">
                  @switch (c.key) {
                    @case ('key') { <span class="mut num">{{ t.key }}</span> }
                    @case ('title') { <button type="button" class="title-btn" (click)="opened.emit(t)">{{ t.title }}</button> }
                    @case ('type') { <span class="mut">{{ typeLabel(t.type) }}</span> }
                    @case ('status') {
                      @if (canMove()(t)) {
                        <select appField class="inline" [attr.aria-label]="'Status of ' + t.key" (change)="emit(t, { statusId: $any($event.target).value })">
                          @for (s of project().statuses; track s.id) { <option [value]="s.id" [selected]="s.id === t.statusId">{{ s.name }}</option> }
                        </select>
                      } @else { <app-badge>{{ statusName(t.statusId) }}</app-badge> }
                    }
                    @case ('assignee') {
                      @if (can('ticket.assign.any')) {
                        <select appField class="inline" [attr.aria-label]="'Assignee of ' + t.key" (change)="emit(t, { assigneeUserId: $any($event.target).value || null })">
                          <option value="">Unassigned</option>
                          @for (p of people(); track p.userId) { <option [value]="p.userId" [selected]="p.userId === t.assigneeUserId">{{ p.name }}</option> }
                        </select>
                      } @else { {{ name(t.assigneeUserId) }} }
                    }
                    @case ('priority') {
                      @if (can('ticket.edit')) {
                        <select appField class="inline" [attr.aria-label]="'Priority of ' + t.key" (change)="emit(t, { priority: $any($event.target).value })">
                          @for (p of priorities; track p) { <option [value]="p" [selected]="p === t.priority">{{ p }}</option> }
                        </select>
                      } @else { {{ t.priority }} }
                    }
                    @case ('points') { <span class="num">{{ t.points ?? '—' }}</span> }
                    @case ('start') { <span class="mut">{{ t.startDate ?? '—' }}</span> }
                    @case ('due') {
                      @if (can('ticket.edit')) {
                        <input appField class="inline" type="date" [attr.aria-label]="'Due date of ' + t.key" [value]="t.dueDate ?? ''" (change)="emit(t, { dueDate: $any($event.target).value || null })" />
                      } @else { <span class="mut">{{ t.dueDate ?? '—' }}</span> }
                    }
                    @case ('labels') { <span class="mut">{{ t.labels.join(', ') || '—' }}</span> }
                    @default { <span class="mut">{{ fieldValue(t, c.key) }}</span> }
                  }
                </td>
              }
            </tr>
          } @empty {
            <tr><td [attr.colspan]="columns().length" class="mut">No tickets match.</td></tr>
          }
        </tbody>
      </table>
    </section>
  `,
})
export class TicketTable {
  readonly project = input.required<Project>();
  readonly rows = input.required<TicketRow[]>();
  readonly people = input<Person[]>([]);
  readonly fields = input<CustomField[]>([]);
  /** Shown columns, comma-separated (URL "cols"). */
  readonly cols = input<string | undefined>();
  /** The page's URL query (the CSV uses the same filter). */
  readonly query = input('');
  readonly canMove = input<(t: TicketRow) => boolean>(() => false);
  readonly changed = output<{ ticket: TicketRow; change: Partial<TicketRow> }>();
  readonly colsChange = output<string | null>();
  readonly opened = output<TicketRow>();

  protected readonly priorities = PRIORITIES;
  protected readonly typeLabel = typeLabel;
  protected readonly sort = signal<{ key: string; dir: 1 | -1 }>({ key: 'key', dir: -1 });
  private readonly widths = signal<Record<string, number>>(JSON.parse(localStorage.getItem(WIDTHS_KEY) ?? '{}'));

  protected readonly allCols = computed<Col[]>(() => [...BUILT_IN, ...this.fields().map((f) => ({ key: `cf:${f.id}`, label: f.name }))]);
  protected readonly shown = computed(() => this.cols()?.split(',').filter(Boolean) ?? DEFAULT_COLS);
  protected readonly columns = computed(() => this.shown().map((k) => this.allCols().find((c) => c.key === k)).filter((c): c is Col => !!c));
  protected readonly csvUrl = computed(() => `/api/projects/${this.project().id}/tickets/export.csv${this.query() ? '?' + this.query() : ''}`);

  protected readonly sorted = computed(() => {
    const { key, dir } = this.sort();
    const statuses = this.project().statuses;
    const v = (t: TicketRow): string | number =>
      key === 'key' ? Number(t.key.split('-').pop())
        : key === 'status' ? statuses.findIndex((s) => s.id === t.statusId)
          : key === 'assignee' ? this.name(t.assigneeUserId)
            : key === 'priority' ? PRIORITIES.indexOf(t.priority)
              : key === 'points' ? (t.points ?? -1)
                : key === 'due' ? (t.dueDate ?? '9999')
                  : key === 'start' ? (t.startDate ?? '9999')
                    : key === 'labels' ? t.labels.join(',')
                      : key.startsWith('cf:') ? this.fieldValue(t, key)
                        : String(t[key as 'title' | 'type']).toLowerCase();
    return [...this.rows()].sort((a, b) => (v(a) < v(b) ? -dir : v(a) > v(b) ? dir : 0));
  });

  /**
   * True when the user has this project permission.
   * @param p Permission name.
   */
  protected can(p: string): boolean {
    return this.project().permissions.includes(p);
  }

  /**
   * Column width in px.
   * @param key Column.
   */
  protected width(key: string): number {
    return this.widths()[key] ?? (key === 'title' ? 320 : key === 'key' ? 90 : 150);
  }

  /**
   * Sorts by a column; again flips it.
   * @param key Column.
   */
  protected sortBy(key: string): void {
    this.sort.update((s) => ({ key, dir: s.key === key ? (-s.dir as 1 | -1) : 1 }));
  }

  /**
   * Shows or hides a column (URL "cols").
   * @param key Column.
   */
  protected toggle(key: string): void {
    const next = this.shown().includes(key) ? this.shown().filter((k) => k !== key) : [...this.shown(), key];
    this.colsChange.emit(next.join(',') === DEFAULT_COLS.join(',') ? null : next.join(','));
  }

  /**
   * Keyboard resize.
   * @param key Column.
   * @param by Pixels.
   */
  protected resize(key: string, by: number): void {
    this.widths.update((w) => ({ ...w, [key]: Math.max(60, Math.min(800, this.width(key) + by)) }));
    localStorage.setItem(WIDTHS_KEY, JSON.stringify(this.widths()));
  }

  /**
   * Drag to resize a column.
   * @param e Pointer down on the grip.
   * @param key Column.
   */
  protected startResize(e: PointerEvent, key: string): void {
    e.preventDefault();
    const [x0, w0] = [e.clientX, this.width(key)];
    const move = (m: PointerEvent) => this.widths.update((w) => ({ ...w, [key]: Math.max(60, Math.min(800, w0 + m.clientX - x0)) }));
    const up = () => {
      removeEventListener('pointermove', move);
      removeEventListener('pointerup', up);
      localStorage.setItem(WIDTHS_KEY, JSON.stringify(this.widths()));
    };
    addEventListener('pointermove', move);
    addEventListener('pointerup', up);
  }

  /**
   * Emits an inline change.
   * @param t The ticket.
   * @param change The fields.
   */
  protected emit(t: TicketRow, change: Partial<TicketRow>): void {
    this.changed.emit({ ticket: t, change });
  }

  /**
   * Status name.
   * @param id Status id.
   */
  protected statusName(id: string): string {
    return this.project().statuses.find((s) => s.id === id)?.name ?? '—';
  }

  /**
   * Assignee name.
   * @param id User id.
   */
  protected name(id: string | null): string {
    return id ? (this.people().find((p) => p.userId === id)?.name ?? 'Former member') : 'Unassigned';
  }

  /**
   * A custom field's value as text.
   * @param t The ticket.
   * @param key "cf:<id>".
   */
  protected fieldValue(t: TicketRow, key: string): string {
    const v = t.fields?.[key.slice(3)];
    if (v === undefined || v === null || v === '') return '—';
    if (Array.isArray(v)) return v.join(', ');
    if (typeof v === 'boolean') return v ? 'Yes' : 'No';
    const person = this.people().find((p) => p.userId === v);
    return person?.name ?? String(v);
  }
}
