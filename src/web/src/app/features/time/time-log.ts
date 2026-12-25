import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, effect, inject, input, signal } from '@angular/core';
import { problem } from '../../core/api/api';
import { localToday } from '../../core/api/work';
import { AskData, AskDialog } from '../../shared/ui/ask-dialog';
import { Button, Field } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { Overlays } from '../../shared/ui/overlays';
import { Toasts } from '../../shared/ui/toast';
import { RunningTimer, TicketTime, TimeApi, TimeEntry, formatMinutes, parseDuration } from './time.api';

/** Time on a ticket (panel and full page): logged vs estimate, log form, start/stop timer, entries. */
@Component({
  selector: 'app-time-log',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Button, DatePipe, Field, Icon],
  styles: `
    :host { display: flex; flex-direction: column; gap: 10px; }
    .meter { height: 8px; border-radius: 4px; background: var(--track); overflow: hidden; }
    .meter > div { height: 8px; background: var(--pri); }
    .meter.over > div { background: var(--late); }
    form { display: grid; grid-template-columns: 110px 150px minmax(0, 1fr) auto; gap: 8px; align-items: end; }
    .entry { display: flex; gap: 8px; align-items: center; } .entry .grow { min-width: 0; overflow-wrap: anywhere; }
    @media (max-width: 640px) { form { grid-template-columns: 1fr 1fr; } form .note, form button { grid-column: span 2; } }
  `,
  template: `
    @if (time(); as t) {
      <div class="row-wrap">
        <h3 style="margin:0;font-size:14px" class="grow">Time</h3>
        <span class="small num"><b>{{ fmt(t.loggedMinutes) }}</b> logged{{ t.estimateHours !== null ? ' of ' + t.estimateHours + 'h estimate' : '' }}</span>
        @if (t.canLog) {
          @if (runningHere()) {
            <button appButton="primary" type="button" (click)="stop()"><span class="dot" style="background:var(--on-block)"></span>Stop timer · {{ elapsed() }}</button>
          } @else {
            <button appButton type="button" [disabled]="!!timer()" [title]="timer() ? 'A timer is running on ' + (timer()!.key ?? 'another ticket') : ''" (click)="start()">Start timer</button>
          }
        }
      </div>
      @if (t.estimateHours) {
        <div class="meter" [class.over]="t.loggedMinutes > t.estimateHours * 60" role="img" [attr.aria-label]="fmt(t.loggedMinutes) + ' logged of ' + t.estimateHours + ' hours'">
          <div [style.width.%]="Math.min(100, (t.loggedMinutes / (t.estimateHours * 60)) * 100)"></div>
        </div>
      }
      @if (t.canLog) {
        <form (submit)="$event.preventDefault(); log()">
          <label class="label">Duration <input appField [value]="duration()" (input)="duration.set($any($event.target).value)" placeholder="1h 30m" /></label>
          <label class="label">Date <input appField type="date" [value]="day()" (change)="day.set($any($event.target).value)" /></label>
          <label class="label note">Note <input appField [value]="note()" (input)="note.set($any($event.target).value)" maxlength="500" placeholder="Optional" /></label>
          <button appButton="primary" type="submit" [disabled]="busy()">Log time</button>
        </form>
        @if (error()) {
          <div class="alert" role="alert">{{ error() }}</div>
        }
      }
      @for (e of t.entries; track e.id) {
        <div class="entry small">
          <b class="num nowrap" style="min-width:56px;flex:none">{{ fmt(e.minutes) }}</b>
          <span class="mut num nowrap" style="width:56px;flex:none">{{ e.day | date: 'd MMM' }}</span>
          <span class="grow ellip">{{ e.userName }}{{ e.note ? ' · ' + e.note : '' }}</span>
          @if (e.canEdit) {
            <button appButton="icon" type="button" [attr.aria-label]="'Edit ' + fmt(e.minutes) + ' on ' + e.day" (click)="edit(e)"><app-icon name="edit" [size]="16" /></button>
            <button appButton="icon" type="button" [attr.aria-label]="'Delete ' + fmt(e.minutes) + ' on ' + e.day" (click)="remove(e)"><app-icon name="trash" [size]="16" /></button>
          }
        </div>
      }
    }
  `,
})
export class TimeLog {
  /** The ticket. */
  readonly ticketId = input.required<string>();
  /** Time API client. */
  private readonly api = inject(TimeApi);
  /** Opens dialogs. */
  private readonly overlays = inject(Overlays);
  /** Shows toast messages. */
  private readonly toasts = inject(Toasts);
  protected readonly Math = Math;
  protected readonly fmt = formatMinutes;
  /** The ticket's time; null while loading. */
  protected readonly time = signal<TicketTime | null>(null);
  /** The user's running timer (any ticket). */
  protected readonly timer = signal<RunningTimer | null>(null);
  /** Duration typed. */
  protected readonly duration = signal('');
  /** Day picked. */
  protected readonly day = signal(localToday());
  /** Note typed. */
  protected readonly note = signal('');
  /** True while saving. */
  protected readonly busy = signal(false);
  /** Error text to show; null when none. */
  protected readonly error = signal<string | null>(null);
  /** Ticks every 30 s while a timer shows. */
  private readonly now = signal(Date.now());

  /** Loads when the ticket changes; ticks the timer label. */
  constructor() {
    effect(() => void this.load(this.ticketId()));
    const tick = setInterval(() => this.now.set(Date.now()), 30_000);
    inject(DestroyRef).onDestroy(() => clearInterval(tick));
  }

  /** True when the running timer is on this ticket. */
  protected runningHere(): boolean {
    return this.timer()?.ticketId === this.ticketId();
  }

  /** Time on the running timer, e.g. "12m". */
  protected elapsed(): string {
    const t = this.timer();
    return t ? formatMinutes(Math.max(0, Math.floor((this.now() - Date.parse(t.startedAt)) / 60_000))) : '';
  }

  /**
   * Loads the ticket's time and the running timer.
   * @param ticketId The ticket.
   */
  private async load(ticketId: string): Promise<void> {
    const [time, timer] = await Promise.all([this.api.forTicket(ticketId), this.api.timer().catch(() => null)]);
    this.time.set(time);
    this.timer.set(timer);
  }

  /** Logs the typed duration. */
  protected async log(): Promise<void> {
    const minutes = parseDuration(this.duration());
    if (!minutes) {
      this.error.set('Enter a duration like 1h 30m, 45m or 1.5.');
      return;
    }
    await this.run(async () => {
      await this.api.log(this.ticketId(), { minutes, day: this.day(), note: this.note().trim() || null });
      this.duration.set('');
      this.note.set('');
    });
  }

  /** Starts the timer here. */
  protected async start(): Promise<void> {
    await this.run(() => this.api.start(this.ticketId()));
  }

  /** Stops the timer and logs it. */
  protected async stop(): Promise<void> {
    await this.run(async () => {
      const r = await this.api.stop();
      this.toasts.show(`${formatMinutes(r.minutes)} logged.`);
    });
  }

  /**
   * Asks for a new duration and saves it.
   * @param e The entry.
   */
  protected edit(e: TimeEntry): void {
    const ask: AskData = { title: 'Edit time', confirm: 'Save', value: formatMinutes(e.minutes), label: 'Duration' };
    this.overlays.openDialog<string | true, AskData, AskDialog>(AskDialog, ask, 'Edit time').closed.subscribe((text) => {
      const minutes = typeof text === 'string' ? parseDuration(text) : null;
      if (typeof text === 'string' && !minutes) this.toasts.show('Enter a duration like 1h 30m.');
      if (minutes) void this.run(() => this.api.edit(e.id, { minutes, day: e.day, note: e.note }));
    });
  }

  /**
   * Asks, then deletes an entry.
   * @param e The entry.
   */
  protected remove(e: TimeEntry): void {
    const ask: AskData = { title: `Delete ${formatMinutes(e.minutes)}?`, confirm: 'Delete', danger: true };
    this.overlays.openDialog<true, AskData, AskDialog>(AskDialog, ask, 'Delete time').closed.subscribe((yes) => {
      if (yes) void this.run(() => this.api.remove(e.id));
    });
  }

  /**
   * Runs a change, shows its error, and reloads.
   * @param action The API call.
   */
  private async run(action: () => Promise<unknown>): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await action();
    } catch (e) {
      this.error.set(problem(e).title);
    } finally {
      this.busy.set(false);
      await this.load(this.ticketId());
    }
  }
}
