import { DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';
import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { problem } from '../../core/api/api';
import { Badge } from '../../shared/ui/avatar-badge';
import { Button, Field } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { CarryOver } from '../projects/projects.api';
import { SprintSummary, SprintsApi, lengthDays, sprintEnd } from './sprints.api';

export interface EditSprintData {
  projectId: string;
  sprint: SprintSummary;
}

/** Canvas EditSprint (desktop dialog; on phones the dialog fills the width like a sheet). Closes with true when saved. */
@Component({
  selector: 'app-edit-sprint',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, Badge, Button, Field, Icon],
  styles: `
    .grid2 { display: grid; grid-template-columns: 1fr 1fr; gap: 12px; }
    .seg { flex-wrap: wrap; align-self: start; }
    @media (max-width: 520px) { .grid2 { grid-template-columns: 1fr; } }
  `,
  template: `
    <div class="stack">
      <div class="row-wrap">
        <h2 class="grow">Edit {{ data.sprint.name }}</h2>
        <app-badge [tone]="data.sprint.status === 'Active' ? 'ok' : 'watch'">{{ data.sprint.status }}</app-badge>
        <button appButton="icon" type="button" aria-label="Close" (click)="ref.close(false)"><app-icon name="close" /></button>
      </div>
      <label class="label">Name <input appField maxlength="60" [value]="name()" (input)="name.set($any($event.target).value)" /></label>
      <span class="mut small" id="es-len">Length</span>
      <div class="seg glass" role="radiogroup" aria-labelledby="es-len">
        @for (w of [1, 2, 3]; track w) {
          <button type="button" role="radio" [attr.aria-checked]="days() === w * 7" (click)="setWeeks(w)">{{ w }}w</button>
        }
        <button type="button" role="radio" [attr.aria-checked]="![7, 14, 21].includes(days())">Custom</button>
      </div>
      <div class="grid2">
        <label class="label">Start <input appField type="date" [value]="start()" (input)="setStart($any($event.target).value)" /></label>
        <label class="label">End <input appField type="date" [value]="end()" [min]="start()" (input)="end.set($any($event.target).value)" /></label>
      </div>
      @if (end() !== data.sprint.endDate) {
        <div class="notice small">
          Was {{ data.sprint.endDate | date: 'EEE d MMM' }} · {{ shift() > 0 ? '+' : '' }}{{ shift() }} day{{ shift() === 1 || shift() === -1 ? '' : 's' }}. Later planned sprints move by the same amount.
        </div>
      }
      <label class="label">Sprint goal <textarea appField rows="2" maxlength="500" [value]="goal()" (input)="goal.set($any($event.target).value)"></textarea></label>
      @if (error()) {
        <div class="alert" role="alert">{{ error() }}</div>
      }
      <div class="row-wrap" style="justify-content:flex-end">
        <button appButton type="button" (click)="ref.close(false)">Cancel</button>
        <button appButton="primary" type="button" [disabled]="busy()" (click)="save()"><app-icon name="check" [size]="16" />Save sprint</button>
      </div>
      <div class="mut small">The same dialog changes a running sprint. A sprint is 3 to 42 days.</div>
    </div>
  `,
})
export class EditSprint {
  /** This dialog; closes with true once saved. */
  protected readonly ref = inject<DialogRef<boolean>>(DialogRef);
  /** Project and sprint to edit. */
  protected readonly data = inject<EditSprintData>(DIALOG_DATA);
  /** Sprints API client. */
  private readonly api = inject(SprintsApi);
  /** Name being edited. */
  protected readonly name = signal(this.data.sprint.name);
  /** Goal being edited. */
  protected readonly goal = signal(this.data.sprint.goal ?? '');
  /** ISO start date. */
  protected readonly start = signal(this.data.sprint.startDate);
  /** ISO end date (inclusive). */
  protected readonly end = signal(this.data.sprint.endDate);
  /** Length in calendar days. */
  protected readonly days = computed(() => lengthDays(this.start(), this.end()));
  /** Days the end date moved. */
  protected readonly shift = computed(() => lengthDays(this.data.sprint.endDate, this.end()) - 1);
  /** True while saving. */
  protected readonly busy = signal(false);
  /** Error text; null when none. */
  protected readonly error = signal<string | null>(null);

  /**
   * Sets a whole-week length from the start date.
   * @param w Weeks.
   */
  protected setWeeks(w: number): void {
    this.end.set(sprintEnd(this.start(), w * 7));
  }

  /**
   * Moves the start and keeps the length.
   * @param value New ISO start date.
   */
  protected setStart(value: string): void {
    if (!value) return;
    const len = this.days();
    this.start.set(value);
    this.end.set(sprintEnd(value, len));
  }

  /** Saves and closes. */
  protected async save(): Promise<void> {
    this.busy.set(true);
    try {
      await this.api.edit(this.data.projectId, this.data.sprint.id, { name: this.name(), goal: this.goal() || null, startDate: this.start(), endDate: this.end() });
      this.ref.close(true);
    } catch (e) {
      this.error.set(problem(e).title);
      this.busy.set(false);
    }
  }
}

export interface CompleteSprintData {
  projectId: string;
  sprint: SprintSummary;
  unfinished: number;
  /** Name of the next planned sprint, if any (one is created otherwise). */
  next: string | null;
  rule: CarryOver;
}

/** Canvas ActiveSprint "Complete sprint" dialog: unfinished tickets go to the next sprint or back to the backlog. */
@Component({
  selector: 'app-complete-sprint',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Button, Icon],
  template: `
    <div class="stack">
      <div class="row-wrap">
        <h2 class="grow">Complete {{ data.sprint.name }}?</h2>
        <button appButton="icon" type="button" aria-label="Close" (click)="ref.close(null)"><app-icon name="close" /></button>
      </div>
      @if (data.unfinished) {
        <div>{{ data.unfinished }} unfinished ticket{{ data.unfinished === 1 ? '' : 's' }}: move to {{ data.next ?? 'a new sprint' }} or back to the backlog.</div>
        <div class="mut small">The completed sprint keeps its history and burndown.</div>
      } @else {
        <div>Every ticket in this sprint is done.</div>
      }
      @if (error()) {
        <div class="alert" role="alert">{{ error() }}</div>
      }
      <div class="row-wrap" style="justify-content:flex-end">
        <button appButton type="button" (click)="ref.close(null)">Cancel</button>
        @if (data.unfinished) {
          <button [appButton]="data.rule === 'Backlog' ? 'primary' : ''" type="button" [disabled]="busy()" (click)="complete('Backlog')">Move to backlog</button>
          <button [appButton]="data.rule === 'Backlog' ? '' : 'primary'" type="button" [disabled]="busy()" (click)="complete('NextSprint')">
            Move to {{ data.next ?? 'next sprint' }}
          </button>
        } @else {
          <button appButton="primary" type="button" [disabled]="busy()" (click)="complete('Backlog')"><app-icon name="check" [size]="16" />Complete sprint</button>
        }
      </div>
    </div>
  `,
})
export class CompleteSprint {
  /** This dialog; closes with a summary text when completed, null when cancelled. */
  protected readonly ref = inject<DialogRef<string | null>>(DialogRef);
  /** The sprint and what happens to its unfinished tickets. */
  protected readonly data = inject<CompleteSprintData>(DIALOG_DATA);
  /** Sprints API client. */
  private readonly api = inject(SprintsApi);
  /** True while saving. */
  protected readonly busy = signal(false);
  /** Error text; null when none. */
  protected readonly error = signal<string | null>(null);

  /**
   * Completes the sprint with the chosen carry-over.
   * @param carryOver Where unfinished tickets go.
   */
  protected async complete(carryOver: CarryOver): Promise<void> {
    this.busy.set(true);
    try {
      const r = await this.api.complete(this.data.projectId, this.data.sprint.id, carryOver);
      this.ref.close(r.moved ? `${this.data.sprint.name} completed. ${r.moved} ticket${r.moved === 1 ? '' : 's'} moved to ${r.to}.` : `${this.data.sprint.name} completed.`);
    } catch (e) {
      this.error.set(problem(e).title);
      this.busy.set(false);
    }
  }
}
