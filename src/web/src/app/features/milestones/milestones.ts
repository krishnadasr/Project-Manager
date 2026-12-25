import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { problem } from '../../core/api/api';
import { Badge } from '../../shared/ui/avatar-badge';
import { ask } from '../../shared/ui/ask-dialog';
import { Button, Field } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { Overlays } from '../../shared/ui/overlays';
import { Toasts } from '../../shared/ui/toast';
import { Project, ProjectsApi } from '../projects/projects.api';
import { TicketPanel } from '../tickets/ticket-panel';
import { typeLabel } from '../tickets/tickets.api';
import { Readiness } from '../qa/qa-run';
import { MILESTONE_STATUSES, Milestone, MilestoneDetail as Detail, MilestoneForm, MilestoneStatus, MilestonesApi } from './milestones.api';

/**
 * Badge tone for a milestone status.
 * @param s The status as shown.
 */
export function milestoneTone(s: MilestoneStatus): 'ok' | 'watch' | 'block' | undefined {
  return s === 'Missed' ? 'block' : s === 'Done' || s === 'Released' ? 'ok' : s === 'Active' ? 'watch' : undefined;
}

/**
 * Whole percent done of a milestone's tickets (0 when it has none).
 * @param m The milestone.
 */
export function percentDone(m: Milestone): number {
  return m.progress.total ? Math.round((100 * m.progress.done) / m.progress.total) : 0;
}

/** Shared bits of the two milestone pages. */
const STYLES = `
  .cards { display: grid; gap: 12px; grid-template-columns: repeat(auto-fill, minmax(280px, 1fr)); }
  .m { all: unset; box-sizing: border-box; cursor: pointer; display: flex; flex-direction: column; gap: 8px; padding: 14px 16px; }
  .m:focus-visible { outline: 2px solid var(--pri); outline-offset: 2px; }
  .bar { height: 8px; border-radius: 99px; background: var(--sub); overflow: hidden; }
  .bar > span { display: block; height: 100%; background: var(--ok); }
  .stats { display: flex; flex-wrap: wrap; gap: 12px; font-size: 13px; }
  .late { color: var(--block); font-weight: 600; }
  .form { display: grid; gap: 12px; grid-template-columns: repeat(2, minmax(0, 1fr)); padding: 16px; }
  .form .full { grid-column: 1 / -1; }
  @media (max-width: 640px) { .form { grid-template-columns: 1fr; } }
`;

/** FR-3.4 + FR-14.5 Milestones and releases of a project (canvas Releases board: table with tests passed, readiness of a release under it). */
@Component({
  selector: 'app-milestones',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, RouterLink, Badge, Button, Field, Icon, Readiness],
  styles: STYLES + `.prog { display: flex; gap: 8px; align-items: center; min-width: 120px; } .prog .bar { flex: 1; } .acts { display: flex; gap: 4px; justify-content: flex-end; } tr.on { background: var(--pri-soft); } @media (min-width: 768px) { td:first-child { min-width: 170px; } }`,
  template: `
    @if (project(); as p) {
      <div class="mut small"><a routerLink="/app/projects">Projects</a> / <a [routerLink]="['/app/projects', p.id]">{{ p.name }}</a></div>
      <div class="page-head">
        <h1>Milestones and releases</h1>
        <div class="grow"></div>
        @if (canManage() && !editing()) {
          <button appButton="primary" type="button" (click)="edit(null)"><app-icon name="plus" [size]="16" />New milestone</button>
        }
      </div>

      @if (editing(); as e) {
        <form class="box form" [attr.aria-label]="e.id ? 'Edit milestone' : 'New milestone'" (submit)="$event.preventDefault(); save(e.id)">
          <label class="label">Name <input appField [value]="e.form.name" (input)="patch({ name: $any($event.target).value })" maxlength="100" required /></label>
          <label class="label"
            >Type
            <select appField (change)="patch({ type: $any($event.target).value })">
              <option value="Milestone" [selected]="e.form.type === 'Milestone'">Milestone</option>
              <option value="Release" [selected]="e.form.type === 'Release'">Release</option>
            </select>
          </label>
          <label class="label">Target date <input appField type="date" [value]="e.form.targetDate ?? ''" (change)="patch({ targetDate: $any($event.target).value || null })" /></label>
          <label class="label"
            >Status
            <select appField (change)="patch({ status: $any($event.target).value })">
              @for (s of statuses; track s) {
                <option [value]="s" [selected]="s === e.form.status">{{ s }}</option>
              }
            </select>
          </label>
          @if (e.form.type === 'Release') {
            <label class="label">Version tag <input appField [value]="e.form.versionTag ?? ''" (input)="patch({ versionTag: $any($event.target).value || null })" maxlength="40" placeholder="v2.1.0" /></label>
          }
          <label class="label full">Description <textarea appField rows="2" maxlength="2000" [value]="e.form.description ?? ''" (input)="patch({ description: $any($event.target).value || null })"></textarea></label>
          <div class="row-wrap full">
            <button appButton="primary" type="submit" [disabled]="!e.form.name.trim()">{{ e.id ? 'Save' : 'Create' }}</button>
            <button appButton="flat" type="button" (click)="editing.set(null)">Cancel</button>
            @if (e.id) {
              <span class="grow"></span>
              <button appButton="danger" type="button" (click)="remove(e.id)">Delete</button>
            }
          </div>
        </form>
      }

      @if (milestones().length) {
        <section class="box" aria-label="Milestones and releases" style="padding:0;overflow-x:auto">
          <table class="table">
            <thead><tr><th scope="col">Release</th><th scope="col">Target date</th><th scope="col">Progress</th><th scope="col">Open bugs</th><th scope="col">Tests passed</th><th scope="col">Status</th><th scope="col"><span class="sr-only">Actions</span></th></tr></thead>
            <tbody>
              @for (m of milestones(); track m.id) {
                <tr [class.on]="m.id === readinessFor()?.id">
                  <td>
                    <a [routerLink]="['/app/projects', p.id, 'milestones', m.id]"><b>{{ m.name }}</b></a>
                    @if (m.type === 'Release') {
                      &ngsp;<app-badge tone="pri">Release{{ m.versionTag ? ' ' + m.versionTag : '' }}</app-badge>
                    }
                  </td>
                  <td data-label="Target date" class="num">{{ m.targetDate ? (m.targetDate | date: 'd MMM yyyy') : '–' }}</td>
                  <td data-label="Progress">
                    <div class="prog">
                      <div class="bar" role="progressbar" [attr.aria-label]="m.name + ' progress'" [attr.aria-valuenow]="pct(m)" aria-valuemin="0" aria-valuemax="100"><span [style.width.%]="pct(m)"></span></div>
                      <span class="num small">{{ pct(m) }}%</span>
                    </div>
                    <span class="mut small">{{ m.progress.done }}/{{ m.progress.total }} tickets</span>
                    @if (m.progress.overdue) {
                      &ngsp;<span class="late small">{{ m.progress.overdue }} overdue</span>
                    }
                  </td>
                  <td data-label="Open bugs" class="num">{{ m.progress.openBugs }}</td>
                  <td data-label="Tests passed" class="num">{{ m.testsPassed === null ? 'not run' : m.testsPassed.toFixed(1) + '%' }}</td>
                  <td data-label="Status"><app-badge [tone]="tone(m.status)">{{ m.status }}</app-badge></td>
                  <td>
                    <div class="acts">
                      @if (m.type === 'Release') {
                        <button appButton="flat" type="button" (click)="readinessId.set(m.id)" [attr.aria-pressed]="m.id === readinessFor()?.id">Readiness</button>
                      }
                      @if (canManage()) {
                        <button appButton="flat" type="button" (click)="edit(m)" [attr.aria-label]="'Edit ' + m.name"><app-icon name="edit" [size]="16" /></button>
                      }
                    </div>
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </section>
        @if (readinessFor(); as r) {
          <section class="box" aria-label="Release readiness" style="padding:16px;margin-top:16px">
            <app-readiness [id]="p.id" [milestoneId]="r.id" [embedded]="true" />
          </section>
        }
      } @else {
        <section class="box stack" style="padding:20px">
          <b>No milestones yet.</b>
          <div class="mut">A milestone groups tickets toward a date; a release adds a version tag. Pick it on a ticket or with bulk edit.</div>
        </section>
      }
    } @else if (error()) {
      <div class="alert" role="alert">{{ error() }}</div>
    } @else {
      <div class="mut">Loading…</div>
    }
  `,
})
export class Milestones {
  /** Project id (route param). */
  readonly id = input.required<string>();
  /** Projects API client. */
  private readonly projectsApi = inject(ProjectsApi);
  /** Milestones API client. */
  private readonly api = inject(MilestonesApi);
  /** Shows toast messages. */
  private readonly toasts = inject(Toasts);
  /** Opens dialogs. */
  private readonly overlays = inject(Overlays);
  /** The project; null while loading. */
  protected readonly project = signal<Project | null>(null);
  /** Its milestones. */
  protected readonly milestones = signal<Milestone[]>([]);
  /** Error text; null when none. */
  protected readonly error = signal<string | null>(null);
  /** Open form: id null = new. */
  protected readonly editing = signal<{ id: string | null; form: MilestoneForm } | null>(null);
  /** Status options. */
  protected readonly statuses = MILESTONE_STATUSES;
  /** Status → badge tone. */
  protected readonly tone = milestoneTone;
  /** Percent done. */
  protected readonly pct = percentDone;
  /** True when the user plans sprints here (same rule as the server). */
  protected readonly canManage = computed(() => this.project()?.permissions.includes('sprint.manage') ?? false);
  /** Release picked for the readiness panel; null = the default. */
  protected readonly readinessId = signal<string | null>(null);
  /** Readiness shown under the table: the picked release, else the next open release by date, else the latest one. */
  protected readonly readinessFor = computed(() => {
    const releases = this.milestones().filter((m) => m.type === 'Release');
    return releases.find((m) => m.id === this.readinessId()) ?? releases.find((m) => m.status !== 'Released' && m.status !== 'Done') ?? releases.at(-1) ?? null;
  });

  /** Loads when the project changes. */
  constructor() {
    effect(() => void this.load(this.id()));
  }

  /**
   * Opens the form for a milestone, or a new one.
   * @param m The milestone; null for new.
   */
  protected edit(m: Milestone | null): void {
    this.editing.set({
      id: m?.id ?? null,
      form: m
        ? { name: m.name, description: m.description, targetDate: m.targetDate, status: m.savedStatus, type: m.type, versionTag: m.versionTag }
        : { name: '', description: null, targetDate: null, status: 'Planned', type: 'Milestone', versionTag: null },
    });
  }

  /**
   * Changes form values.
   * @param values Changed fields.
   */
  protected patch(values: Partial<MilestoneForm>): void {
    this.editing.update((e) => (e ? { ...e, form: { ...e.form, ...values } } : e));
  }

  /**
   * Creates or saves.
   * @param id The milestone; null for new.
   */
  protected async save(id: string | null): Promise<void> {
    const form = this.editing()!.form;
    try {
      await (id ? this.api.update(this.id(), id, form) : this.api.create(this.id(), form));
      this.editing.set(null);
      await this.load(this.id());
    } catch (e) {
      this.toasts.show(problem(e).title);
    }
  }

  /**
   * Deletes a milestone; its tickets stay.
   * @param id The milestone.
   */
  protected async remove(id: string): Promise<void> {
    if (!(await ask(this.overlays, { title: 'Delete this milestone?', body: 'Its tickets stay, without a milestone.', confirm: 'Delete', danger: true }))) return;
    try {
      await this.api.remove(this.id(), id);
      this.editing.set(null);
      await this.load(this.id());
    } catch (e) {
      this.toasts.show(problem(e).title);
    }
  }

  /**
   * Loads the project and its milestones.
   * @param id The project id.
   */
  private async load(id: string): Promise<void> {
    try {
      const [p, list] = await Promise.all([this.projectsApi.get(id), this.api.list(id)]);
      this.project.set(p);
      this.milestones.set(list);
    } catch (e) {
      this.error.set(problem(e).status === 404 ? 'This project doesn’t exist or you don’t have access.' : problem(e).title);
    }
  }
}

/** One milestone: progress, overdue, open bugs and its tickets. */
@Component({
  selector: 'app-milestone-detail',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, RouterLink, Badge, Button],
  styles: STYLES + `
    .t { all: unset; box-sizing: border-box; cursor: pointer; width: 100%; display: grid; grid-template-columns: 80px 1fr auto; gap: 10px; align-items: center; padding: 10px 16px; border-top: 1px solid var(--line); }
    .t:hover { background: var(--pri-soft); }
    .t:focus-visible { outline: 2px solid var(--pri); outline-offset: -2px; }
    .t.done .title { text-decoration: line-through; color: var(--mut); }
  `,
  template: `
    @if (detail(); as d) {
      <div class="mut small"><a [routerLink]="['/app/projects', id(), 'milestones']">Milestones and releases</a></div>
      <div class="page-head">
        <h1>{{ d.milestone.name }}</h1>
        @if (d.milestone.type === 'Release') {
          <app-badge tone="pri">Release{{ d.milestone.versionTag ? ' ' + d.milestone.versionTag : '' }}</app-badge>
        }
        <app-badge [tone]="tone(d.milestone.status)">{{ d.milestone.status }}</app-badge>
        <div class="grow"></div>
        <a appButton [routerLink]="['/app/projects', id(), 'milestones', milestoneId(), 'readiness']">Release readiness</a>
      </div>
      <section class="box stack" style="padding:16px">
        <div class="mut small">{{ d.milestone.targetDate ? 'Target ' + (d.milestone.targetDate | date: 'd MMM yyyy') : 'No target date' }}</div>
        @if (d.milestone.description) {
          <div>{{ d.milestone.description }}</div>
        }
        <div class="bar" role="progressbar" aria-label="Progress" [attr.aria-valuenow]="pct(d.milestone)" aria-valuemin="0" aria-valuemax="100">
          <span [style.width.%]="pct(d.milestone)"></span>
        </div>
        <div class="stats">
          <span><b>{{ pct(d.milestone) }}%</b> done</span>
          <span>{{ d.milestone.progress.done }}/{{ d.milestone.progress.total }} tickets</span>
          <span>{{ d.milestone.progress.donePoints }}/{{ d.milestone.progress.totalPoints }} pts</span>
          <span [class.late]="d.milestone.progress.overdue">{{ d.milestone.progress.overdue }} overdue</span>
          <span>{{ d.milestone.progress.openBugs }} open bugs</span>
        </div>
      </section>
      <section class="box" style="padding:6px 0;margin-top:16px" aria-label="Tickets">
        <h2 style="font-size:15px;margin:8px 16px">Tickets · {{ d.tickets.length }}</h2>
        @for (t of d.tickets; track t.id) {
          <button type="button" class="t" [class.done]="t.done" (click)="open(t.key)">
            <span class="mut small num">{{ t.key }}</span>
            <span><span class="title">{{ t.title }}</span><span class="mut small"> · {{ typeLabel(t.type) }}</span></span>
            <app-badge [tone]="t.done ? 'ok' : undefined">{{ statusName(d, t.statusId) }}</app-badge>
          </button>
        } @empty {
          <div class="mut small" style="padding:4px 16px 10px">No tickets yet. Set the milestone on a ticket or with bulk edit in the List view.</div>
        }
      </section>
    } @else if (error()) {
      <div class="alert" role="alert">{{ error() }}</div>
    } @else {
      <div class="mut">Loading…</div>
    }
  `,
})
export class MilestoneDetail {
  /** Project id (route param). */
  readonly id = input.required<string>();
  /** Milestone id (route param). */
  readonly milestoneId = input.required<string>();
  /** Milestones API client. */
  private readonly api = inject(MilestonesApi);
  /** Opens dialogs and side panels. */
  private readonly overlays = inject(Overlays);
  /** The milestone with its tickets; null while loading. */
  protected readonly detail = signal<Detail | null>(null);
  /** Error text; null when none. */
  protected readonly error = signal<string | null>(null);
  /** Status → badge tone. */
  protected readonly tone = milestoneTone;
  /** Percent done. */
  protected readonly pct = percentDone;
  /** Ticket type → label. */
  protected readonly typeLabel = typeLabel;

  /** Loads when the ids change. */
  constructor() {
    effect(() => void this.load(this.id(), this.milestoneId()));
  }

  /**
   * Status name of a ticket.
   * @param d The detail.
   * @param id Status id.
   */
  protected statusName(d: Detail, id: string): string {
    return d.statuses.find((s) => s.id === id)?.name ?? '—';
  }

  /**
   * Opens a ticket in the side panel; reloads after.
   * @param key Ticket key.
   */
  protected open(key: string): void {
    this.overlays.openSidePanel(TicketPanel, { key }, `Ticket ${key}`).closed.subscribe(() => void this.load(this.id(), this.milestoneId()));
  }

  /**
   * Loads the milestone.
   * @param projectId The project.
   * @param id The milestone.
   */
  private async load(projectId: string, id: string): Promise<void> {
    try {
      this.detail.set(await this.api.get(projectId, id));
    } catch (e) {
      this.error.set(problem(e).status === 404 ? 'This milestone doesn’t exist or you don’t have access.' : problem(e).title);
    }
  }
}
