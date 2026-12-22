import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { problem } from '../../core/api/api';
import { AuthService } from '../../core/auth/auth.service';
import { Button, Field } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { PeopleApi, Team } from '../people/people.api';
import { ProjectRow, ProjectsApi } from '../projects/projects.api';
import { LoadTable } from './load-table';
import { Workload, WorkloadApi } from './workload.api';

/** Weeks shown at once. */
const WEEKS = 6;

/** Canvas Workload: who has how much planned, week by week (FR-6.2). */
@Component({
  selector: 'app-workload',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Button, Field, Icon, LoadTable],
  styles: `
    .bar { display: flex; flex-wrap: wrap; gap: 8px; align-items: center; margin-bottom: 14px; }
    .bar select { width: auto; min-width: 150px; }
    .key { display: inline-flex; align-items: center; gap: 6px; }
    .key i { width: 14px; height: 14px; border-radius: 4px; border: 1px solid var(--line); }
    @media (max-width: 600px) { .bar select { flex: 1 1 40%; min-width: 0; } }
  `,
  template: `
    <div class="page-head"><h1>Workload</h1></div>
    <div class="bar">
      <select appField aria-label="Project" (change)="project.set($any($event.target).value)">
        <option value="">All projects</option>
        @for (p of projects(); track p.id) {
          <option [value]="p.id">{{ p.name }}</option>
        }
      </select>
      <select appField aria-label="Team" (change)="team.set($any($event.target).value)">
        <option value="">All teams</option>
        @for (t of teams(); track t.id) {
          <option [value]="t.id">{{ t.name }}</option>
        }
      </select>
      <span class="row-wrap">
        <button appButton="icon" type="button" aria-label="Earlier weeks" (click)="move(-WEEKS)"><app-icon name="chevronRight" [size]="16" style="transform:rotate(180deg)" /></button>
        <button appButton type="button" [disabled]="!from()" (click)="from.set('')">This week</button>
        <button appButton="icon" type="button" aria-label="Later weeks" (click)="move(WEEKS)"><app-icon name="chevronRight" [size]="16" /></button>
      </span>
    </div>
    @if (error()) {
      <div class="alert" role="alert">{{ error() }}</div>
    } @else if (data(); as d) {
      @if (d.people.length) {
        <section class="box" style="padding:12px" aria-label="Workload by week"><app-load-table [data]="d" /></section>
        <div class="row-wrap mut small" style="margin-top:10px;gap:6px 16px">
          <span class="key"><i style="background:var(--sub)"></i>under 80%</span>
          <span class="key"><i style="background:color-mix(in srgb, var(--ok) 16%, transparent)"></i>80–100%</span>
          <span class="key"><i style="background:color-mix(in srgb, var(--block) 16%, transparent);border-color:var(--block)"></i>over 100%</span>
          <span>Hours left on open tickets against weekly hours, less holidays, leave and focus time. “2 ?” means two tickets have no hours. Past days don’t count.</span>
        </div>
        @if (onlyMe()) {
          <div class="mut small" style="margin-top:6px">You see your own row. Project Managers, Team Leads and managers see their people.</div>
        }
      } @else {
        <div class="box mut" style="padding:16px">Nobody to show for this project and team.</div>
      }
    } @else {
      <div class="mut">Loading…</div>
    }
  `,
})
export class WorkloadPage {
  /** Weeks per step. */
  protected readonly WEEKS = WEEKS;
  /** Workload API client. */
  private readonly api = inject(WorkloadApi);
  /** Signed-in user. */
  private readonly auth = inject(AuthService);
  /** Projects for the filter. */
  protected readonly projects = signal<ProjectRow[]>([]);
  /** Active teams for the filter. */
  protected readonly teams = signal<Team[]>([]);
  /** Picked project id. */
  protected readonly project = signal('');
  /** Picked team id. */
  protected readonly team = signal('');
  /** First week; '' = this week. */
  protected readonly from = signal('');
  /** The table; null while loading. */
  protected readonly data = signal<Workload | null>(null);
  /** Error text to show; null when none. */
  protected readonly error = signal<string | null>(null);
  /** True when only the user's own row came back. */
  protected readonly onlyMe = computed(() => {
    const p = this.data()?.people;
    return !this.project() && !this.team() && p?.length === 1 && p[0].userId === this.auth.me()?.userId;
  });

  /** Loads the filters once, and the table whenever one changes. */
  constructor() {
    inject(ProjectsApi).list().then((p) => this.projects.set(p), () => undefined);
    inject(PeopleApi).teams().then((t) => this.teams.set(t.filter((x) => !x.archived)), () => undefined);
    effect(() => void this.load({ from: this.from(), weeks: WEEKS, projectId: this.project(), teamId: this.team() }));
  }

  /**
   * Moves the weeks.
   * @param weeks How many, negative for earlier.
   */
  protected move(weeks: number): void {
    const first = this.data()?.weeks[0];
    if (!first) return;
    const d = new Date(`${first}T00:00:00Z`);
    d.setUTCDate(d.getUTCDate() + weeks * 7);
    this.from.set(d.toISOString().slice(0, 10));
  }

  /**
   * Reads the table; an answer for older filters is dropped.
   * @param q The filters.
   */
  private async load(q: { from: string; weeks: number; projectId: string; teamId: string }): Promise<void> {
    try {
      const d = await this.api.weeks(q);
      if (q.from !== this.from() || q.projectId !== this.project() || q.teamId !== this.team()) return;
      this.data.set(d);
      this.error.set(null);
    } catch (e) {
      this.error.set(problem(e).title);
    }
  }
}
