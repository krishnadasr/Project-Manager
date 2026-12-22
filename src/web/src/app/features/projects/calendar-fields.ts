import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, input, model } from '@angular/core';
import { Button, Field } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { Weekday } from './projects.api';

/** Weekdays Monday first, with short labels. */
export const WEEKDAYS: { value: Weekday; short: string }[] = [
  { value: 'Monday', short: 'Mon' },
  { value: 'Tuesday', short: 'Tue' },
  { value: 'Wednesday', short: 'Wed' },
  { value: 'Thursday', short: 'Thu' },
  { value: 'Friday', short: 'Fri' },
  { value: 'Saturday', short: 'Sat' },
  { value: 'Sunday', short: 'Sun' },
];

/** Working days and holidays, for a project and for the organization (FR-3.7, FR-2.3). */
@Component({
  selector: 'app-calendar-fields',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, Button, Field, Icon],
  styles: `
    :host { display: grid; gap: 14px; }
    .part { display: grid; gap: 6px; }
    .chips { display: flex; flex-wrap: wrap; gap: 6px; }
    .chip { display: inline-flex; align-items: center; gap: 6px; min-height: 32px; padding: 0 12px; border-radius: 999px; border: 1px solid var(--line); background: var(--card); font: inherit; font-size: 13px; cursor: pointer; color: var(--ink); }
    .chip[aria-pressed='true'] { background: var(--pri-soft); border-color: var(--pri); color: var(--pri); font-weight: 600; }
    .chip:disabled { cursor: default; opacity: .7; }
    span.chip { cursor: default; }
    input { width: auto; }
  `,
  template: `
    <div class="part">
      <span class="mut small" id="work-label">Working days</span>
      <div class="chips" role="group" aria-labelledby="work-label">
        @for (d of weekdays; track d.value) {
          <button type="button" class="chip" [attr.aria-pressed]="workingDays().includes(d.value)" [attr.title]="d.value" [disabled]="disabled()" (click)="toggle(d.value)">{{ d.short }}</button>
        }
      </div>
    </div>
    <div class="part">
      <span class="mut small" id="hol-label">Holidays · skipped in working days and the burndown</span>
      <div class="chips" role="group" aria-labelledby="hol-label">
        @for (h of holidays(); track h) {
          <span class="chip">{{ h | date: 'EEE d MMM y' }}
            @if (!disabled()) {
              <button appButton="icon" type="button" style="width:22px;height:22px" [attr.aria-label]="'Remove holiday ' + h" (click)="remove(h)"><app-icon name="close" [size]="12" /></button>
            }
          </span>
        } @empty {
          <span class="mut small">No holidays.</span>
        }
      </div>
      @if (!disabled()) {
        <div class="row-wrap">
          <input appField type="date" aria-label="Holiday date" #hol />
          <button appButton type="button" (click)="add(hol.value); hol.value = ''"><app-icon name="plus" [size]="16" />Add holiday</button>
        </div>
      }
    </div>
  `,
})
export class CalendarFields {
  /** Picked weekdays. */
  readonly workingDays = model.required<Weekday[]>();
  /** Days off, YYYY-MM-DD, sorted. */
  readonly holidays = model.required<string[]>();
  /** Read-only. */
  readonly disabled = input(false);
  /** The seven days. */
  protected readonly weekdays = WEEKDAYS;

  /**
   * Turns a working day on or off.
   * @param d The weekday.
   */
  protected toggle(d: Weekday): void {
    this.workingDays.update((l) => (l.includes(d) ? l.filter((x) => x !== d) : [...l, d]));
  }

  /**
   * Adds a holiday, in order, once.
   * @param date YYYY-MM-DD.
   */
  protected add(date: string): void {
    if (date && !this.holidays().includes(date)) this.holidays.update((l) => [...l, date].sort());
  }

  /**
   * Removes a holiday.
   * @param date YYYY-MM-DD.
   */
  protected remove(date: string): void {
    this.holidays.update((l) => l.filter((h) => h !== date));
  }
}
