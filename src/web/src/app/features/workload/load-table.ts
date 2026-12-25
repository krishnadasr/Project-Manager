import { DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';
import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { problem } from '../../core/api/api';
import { Button } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { Overlays } from '../../shared/ui/overlays';
import { CellTicket, Load, Workload, WorkloadApi, loadTone } from './workload.api';

/** What is behind one cell of the workload. */
interface CellData {
  userId: string;
  name: string;
  week: string;
  load: Load;
}

/** The tickets planned for one person in one week. */
@Component({
  selector: 'app-load-cell',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, RouterLink, Button, Icon],
  styles: `
    .t { display: grid; grid-template-columns: 72px minmax(0, 1fr) auto; gap: 2px 10px; padding: 10px 0; border-top: 1px solid var(--line); color: inherit; text-decoration: none; }
    .t:hover b { text-decoration: underline; }
    .t .mut { grid-column: 2; }
  `,
  template: `
    <div class="stack">
      <div class="row-wrap">
        <h2 class="grow">{{ data.name }}, week of {{ data.week | date: 'd MMM' }}</h2>
        <button appButton="icon" type="button" aria-label="Close" (click)="ref.close()"><app-icon name="close" /></button>
      </div>
      <div class="num">{{ data.load.planned }} of {{ data.load.available }} h planned{{ data.load.leaveDays ? ' · ' + data.load.leaveDays + ' days off' : '' }}</div>
      @if (error()) {
        <div class="alert" role="alert">{{ error() }}</div>
      } @else {
        <div>
          @for (t of tickets(); track t.id) {
            <a class="t" [routerLink]="['/app/tickets', t.key]" (click)="ref.close()"><b class="num">{{ t.key }}</b><span>{{ t.title }}</span><span class="num">{{ t.hours === null ? 'no hours' : t.hours + ' h' }}</span><span class="mut small">{{ t.why }}</span></a>
          } @empty {
            <div class="mut">{{ tickets() ? 'Nothing planned this week.' : 'Loading…' }}</div>
          }
        </div>
      }
    </div>
  `,
})
export class LoadCell {
  /** This dialog. */
  protected readonly ref = inject<DialogRef>(DialogRef);
  /** Person, week and load. */
  protected readonly data = inject<CellData>(DIALOG_DATA);
  /** The tickets; null while loading. */
  protected readonly tickets = signal<CellTicket[] | null>(null);
  /** Error text to show; null when none. */
  protected readonly error = signal<string | null>(null);

  /** Reads the tickets. */
  constructor() {
    inject(WorkloadApi).cell(this.data.userId, this.data.week).then((t) => this.tickets.set(t), (e) => this.error.set(problem(e).title));
  }
}

/** People by weeks with load colours; a cell opens its tickets (canvas Workload, FR-6.2). Also a dashboard widget. */
@Component({
  selector: 'app-load-table',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, RouterLink],
  styles: `
    :host { display: block; position: relative; overflow-x: auto; } /* relative: keeps the screen-reader text inside the scroll box */
    table { border-collapse: separate; border-spacing: 4px; width: 100%; }
    th { font-size: 12px; font-weight: 600; color: var(--mut); text-align: center; white-space: nowrap; padding: 4px; }
    tbody th { text-align: left; font-size: 13px; color: var(--ink); position: sticky; left: 0; background: var(--card); max-width: 150px; }
    tbody th a { display: block; overflow: hidden; text-overflow: ellipsis; color: inherit; text-decoration: none; }
    td { padding: 0; min-width: 76px; }
    button { all: unset; box-sizing: border-box; display: grid; place-items: center; width: 100%; min-height: 46px; border-radius: 10px; cursor: pointer; text-align: center; border: 1px solid transparent; font-variant-numeric: tabular-nums; }
    button:focus-visible { outline: 2px solid var(--pri); outline-offset: 1px; }
    button small { font-size: 11px; color: var(--mut); }
    .light { background: var(--sub); }
    .normal { background: color-mix(in srgb, var(--ok) 16%, transparent); }
    .over { background: color-mix(in srgb, var(--block) 16%, transparent); color: var(--block); border-color: var(--block); }
    .over small { color: inherit; }
    .away { background: var(--sub); color: var(--mut); border-style: dashed; border-color: var(--line); }
  `,
  template: `
    <table>
      <caption class="sr-only">Planned hours against available hours per person and week</caption>
      <thead><tr><th scope="col"><span class="sr-only">Person</span></th>@for (w of data().weeks; track w) {<th scope="col">{{ w | date: 'd MMM' }}</th>}</tr></thead>
      <tbody>
        @for (p of data().people; track p.userId) {
          <tr>
            <th scope="row"><a [routerLink]="['/app/people', p.userId]">{{ p.name }}</a></th>
            @for (c of p.cells; track $index) {
              <td>
                <button type="button" [class]="tone(c)" (click)="open(p.userId, p.name, data().weeks[$index], c)">
                  <span class="sr-only">{{ p.name }}, week of {{ data().weeks[$index] | date: 'd MMMM' }}:</span>
                  <b>{{ c.planned }} / {{ c.available }}</b>
                  <small>{{ c.over ? (c.percent === null ? 'over' : pct(c) + ' over') : !c.available ? 'off' : pct(c) }}{{ c.noEstimate ? ' · ' + c.noEstimate + ' ?' : '' }}</small>
                  <span class="sr-only">{{ spoken(c) }}</span>
                </button>
              </td>
            }
          </tr>
        }
      </tbody>
    </table>
  `,
})
export class LoadTable {
  /** The people and weeks. */
  readonly data = input.required<Workload>();
  /** Opens the cell's tickets. */
  private readonly overlays = inject(Overlays);
  /** Colour class of a load. */
  protected readonly tone = loadTone;

  /**
   * Whole percent.
   * @param c The load.
   */
  protected pct(c: Load): string {
    // Never round 100.4% down to a red "100%".
    return `${c.over ? Math.ceil(c.percent!) : Math.round(c.percent ?? 0)}%`;
  }

  /**
   * What a screen reader hears after the numbers of a cell.
   * @param c The load.
   */
  protected spoken(c: Load): string {
    return `planned of available hours${c.over ? ', over capacity' : ''}${c.leaveDays ? `, ${c.leaveDays} ${c.leaveDays === 1 ? 'day' : 'days'} off` : ''}${c.noEstimate ? `, ${c.noEstimate} ${c.noEstimate === 1 ? 'ticket' : 'tickets'} without hours` : ''}`;
  }

  /** Opens the tickets of a cell. */
  protected open(userId: string, name: string, week: string, load: Load): void {
    this.overlays.openDialog(LoadCell, { userId, name, week, load }, `Work of ${name}`);
  }
}
