import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';

/** GET /api/tickets/{id}/times. Days with one decimal, calendar time. */
interface Times {
  leadDays: number | null;
  cycleDays: number | null;
  statuses: { status: string; days: number; current: boolean }[];
}

/** Ticket panel → Time in status (FR-7.1). The Git stages are in the Development section. */
@Component({
  selector: 'app-ticket-times',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: `
    .srow { display: grid; grid-template-columns: 130px minmax(0, 1fr) 60px; gap: 10px; align-items: center; min-height: 26px; }
    .meter { height: 8px; border-radius: 4px; background: var(--track); }
    .meter div { height: 8px; border-radius: 4px; background: var(--chart-1); }
    .n { text-align: right; }
  `,
  template: `
    @if (times(); as t) {
      <section aria-label="Time in status" class="stack">
        <h3>Time in status</h3>
        <div class="small mut">
          @if (t.leadDays !== null) { Lead time <b class="num">{{ t.leadDays }} days</b> } @else { Not done yet }
          @if (t.cycleDays !== null) { · Cycle time <b class="num">{{ t.cycleDays }} days</b> }
        </div>
        <div>
          @for (s of t.statuses; track s.status) {
            <div class="srow"><span>{{ s.status }}{{ s.current ? ' (now)' : '' }}</span><div class="meter"><div [style.width.%]="(s.days / max()) * 100"></div></div><span class="num n">{{ s.days }} d</span></div>
          }
        </div>
      </section>
    }
  `,
})
export class TicketTimes {
  /** The ticket. */
  readonly ticketId = input.required<string>();
  /** Its status: a move reloads the times. */
  readonly statusId = input<string>();
  private readonly http = inject(HttpClient);
  protected readonly times = signal<Times | null>(null);
  /** Longest status (scales the bars). */
  protected readonly max = computed(() => Math.max(0.1, ...(this.times()?.statuses.map((s) => s.days) ?? [])));

  /** Loads the times of the ticket. */
  constructor() {
    effect(() => {
      this.statusId();
      firstValueFrom(this.http.get<Times>(`/api/tickets/${this.ticketId()}/times`)).then((t) => this.times.set(t), () => this.times.set(null));
    });
  }
}
