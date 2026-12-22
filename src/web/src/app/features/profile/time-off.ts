import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { problem } from '../../core/api/api';
import { localToday } from '../../core/api/work';
import { Button, Field } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { MyTimeOff, PeopleApi } from '../people/people.api';

/** Profile > Time off: the user's own leave (FR-2.3). */
@Component({
  selector: 'app-time-off',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, Button, Field, Icon],
  host: { class: 'box', style: 'padding:16px;display:flex;flex-direction:column;gap:14px' },
  styles: `
    h2 { margin: 0; font-size: 15px; }
    .two { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 12px; }
    .off { display: flex; align-items: center; gap: 10px; min-height: 40px; }
    .off + .off { border-top: 1px solid var(--line); }
    .check { display: flex; align-items: center; gap: 8px; }
  `,
  template: `
    <h2 id="off">Time off</h2>
    <div class="mut small">Your leave lowers your capacity. Managers see the dates, never the note.</div>
    <form class="stack" (submit)="$event.preventDefault(); add(from.value, to.value, half.checked, note.value)">
      <div class="two">
        <label class="label">First day <input appField #from type="date" [value]="today" (change)="to.value < from.value ? (to.value = from.value) : null" required /></label>
        <label class="label">Last day <input appField #to type="date" [value]="today" required /></label>
      </div>
      <label class="check"><input #half type="checkbox" /> Half days</label>
      <label class="label">Note (only you see it) <input appField #note maxlength="200" /></label>
      @if (error()) {
        <div class="alert" role="alert">{{ error() }}</div>
      }
      <div class="row-wrap"><button appButton type="submit"><app-icon name="plus" [size]="16" />Add time off</button></div>
    </form>
    <div>
      @for (t of list(); track t.id) {
        <div class="off" [class.mut]="t.endDate < today">
          <span class="grow">{{ t.startDate | date: 'd MMM y' }}@if (t.endDate !== t.startDate) { – {{ t.endDate | date: 'd MMM y' }}}{{ t.halfDay ? ' · half days' : '' }}@if (t.reason) {<div class="mut small">{{ t.reason }}</div>}</span>
          <button appButton="icon" type="button" [attr.aria-label]="'Remove time off from ' + t.startDate" (click)="remove(t)"><app-icon name="close" [size]="16" /></button>
        </div>
      } @empty {
        <span class="mut small">No time off planned.</span>
      }
    </div>
  `,
})
export class TimeOff {
  /** People API client. */
  private readonly api = inject(PeopleApi);
  /** Today, YYYY-MM-DD. */
  protected readonly today = localToday();
  /** The user's leave, newest first. */
  protected readonly list = signal<MyTimeOff[]>([]);
  /** Error text to show; null when none. */
  protected readonly error = signal<string | null>(null);

  /** Reads the list. */
  constructor() {
    void this.run(async () => undefined);
  }

  /** Adds leave. */
  protected add(startDate: string, endDate: string, halfDay: boolean, reason: string): Promise<void> {
    return this.run(() => this.api.addTimeOff({ startDate, endDate, halfDay, reason: reason || null }));
  }

  /**
   * Removes leave.
   * @param t The entry.
   */
  protected remove(t: MyTimeOff): Promise<void> {
    return this.run(() => this.api.removeTimeOff(t.id));
  }

  /**
   * Runs a change, then reads the list again.
   * @param call The change.
   */
  private async run(call: () => Promise<unknown>): Promise<void> {
    this.error.set(null);
    try {
      await call();
      this.list.set(await this.api.timeOff());
    } catch (e) {
      this.error.set(problem(e).title);
    }
  }
}
