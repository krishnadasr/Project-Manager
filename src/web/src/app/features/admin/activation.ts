import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { problem } from '../../core/api/api';

const LABEL: Record<string, string> = {
  signup_completed: 'Signed up',
  org_named: 'Named the workspace',
  invite_sent: 'Sent an invite',
  first_project_created: 'Created a project',
  first_ticket_created: 'Created a ticket',
  first_teammate_joined: 'A teammate joined',
  sample_deleted: 'Deleted the sample',
};
const PERIODS = [
  { days: 30, label: 'Last 30 days' },
  { days: 90, label: 'Last 90 days' },
  { days: 0, label: 'All time' },
];

/** /app/admin/activation: how far new organizations get, as counts without names (FR-13.4). Product operators (Admin:Emails) only; the server answers 404 to everyone else. */
@Component({
  selector: 'app-activation',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink],
  styles: `
    section { padding: 16px; display: grid; gap: 10px; max-width: 860px; }
    .step { display: grid; grid-template-columns: 170px minmax(0, 1fr) 110px; gap: 12px; align-items: center; min-height: 32px; }
    .meter { height: 10px; border-radius: 4px; background: var(--track); }
    .meter div { height: 10px; border-radius: 4px; background: var(--chart-1); }
    .n { text-align: right; }
    @media (max-width: 640px) { .step { grid-template-columns: minmax(0, 1fr) auto; } .meter { grid-column: 1 / -1; grid-row: 2; } }
  `,
  template: `
    <div class="mut small"><a routerLink="/app/admin/inbox">Beta inbox</a></div>
    <div class="page-head">
      <h1 class="grow">Activation funnel</h1>
      <div class="seg glass" role="radiogroup" aria-label="Organizations that signed up in">
        @for (p of periods; track p.days) { <button type="button" role="radio" [attr.aria-checked]="days() === p.days" (click)="days.set(p.days)">{{ p.label }}</button> }
      </div>
    </div>
    @if (error()) {
      <div class="notice">{{ error() }}</div>
    } @else if (steps(); as s) {
      <section class="box" aria-label="Funnel">
        @for (x of s; track x.name) {
          <div class="step"><span>{{ label[x.name] ?? x.name }}</span><div class="meter"><div [style.width.%]="share(x.orgs)"></div></div><span class="n num"><b>{{ x.orgs }}</b>&ngsp;<span class="mut small">{{ total() ? share(x.orgs) + '%' : '' }}</span></span></div>
        }
        <div class="mut small">Organizations that signed up in the period and reached each step. Counts only: no names, no users.</div>
      </section>
    } @else {
      <div class="mut">Loading…</div>
    }
  `,
})
export class Activation {
  private readonly http = inject(HttpClient);
  protected readonly label = LABEL;
  protected readonly periods = PERIODS;
  /** Period in days; 0 = all time. */
  protected readonly days = signal(30);
  protected readonly steps = signal<{ name: string; orgs: number }[] | null>(null);
  protected readonly total = computed(() => this.steps()?.[0]?.orgs ?? 0);
  protected readonly error = signal<string | null>(null);

  /** Loads the funnel for the period. */
  constructor() {
    effect(() => {
      const days = this.days();
      firstValueFrom(this.http.get<{ name: string; orgs: number }[]>('/api/admin/activation', { params: { days } })).then(
        (s) => this.steps.set(s),
        (e: unknown) => this.error.set(problem(e).title),
      );
    });
  }

  /**
   * Share of the organizations that signed up.
   * @param n Organizations.
   */
  protected share(n: number): number {
    return this.total() ? Math.round((n / this.total()) * 100) : 0;
  }
}
