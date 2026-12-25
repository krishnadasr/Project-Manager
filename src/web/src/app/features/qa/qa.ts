import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { problem } from '../../core/api/api';
import { Badge } from '../../shared/ui/avatar-badge';
import { ask } from '../../shared/ui/ask-dialog';
import { Button, Field } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { Overlays } from '../../shared/ui/overlays';
import { Toasts } from '../../shared/ui/toast';
import { Milestone, MilestonesApi } from '../milestones/milestones.api';
import { Project, ProjectMember, ProjectsApi } from '../projects/projects.api';
import { PRIORITIES } from '../tickets/tickets.api';
import { TicketsApi } from '../tickets/tickets.api';
import { CaseForm, CaseRow, QaApi, RESULT_LABEL, RunForm, RunRow, Suite, passRateText, resultTone } from './qa.api';

/** Shared QA styles. */
export const QA_STYLES = `
  .rows { padding: 0; overflow: hidden; }
  .r { all: unset; box-sizing: border-box; cursor: pointer; width: 100%; display: grid; grid-template-columns: 1fr auto; gap: 4px 12px; align-items: center; padding: 10px 16px; border-top: 1px solid var(--line); }
  .r:first-child { border-top: 0; }
  .r:hover { background: var(--pri-soft); }
  .r:focus-visible { outline: 2px solid var(--pri); outline-offset: -2px; }
  .meta { display: flex; flex-wrap: wrap; gap: 6px 10px; font-size: 13px; color: var(--mut); }
  .form { display: grid; gap: 12px; grid-template-columns: repeat(2, minmax(0, 1fr)); padding: 16px; }
  .form .full { grid-column: 1 / -1; }
  .bar { display: flex; height: 8px; border-radius: 99px; background: var(--sub); overflow: hidden; }
  .bar .p { background: var(--ok); }
  .bar .f { background: var(--block); }
  .bar .b { background: var(--watch); }
  .bar .s { background: var(--mut); opacity: .5; }
  .checks { display: flex; flex-wrap: wrap; gap: 6px; }
  .checks label { display: inline-flex; gap: 4px; align-items: center; padding: 4px 8px; border: 1px solid var(--line); border-radius: 8px; font-size: 13px; }
  .split { display: flex; flex-wrap: wrap; gap: 16px; align-items: flex-start; }
  .split > .main { flex: 2 1 520px; min-width: 0; }
  .form.side { flex: 1 1 320px; min-width: 0; grid-template-columns: 1fr; }
  .link { all: unset; cursor: pointer; color: var(--pri); min-height: 24px; display: inline-flex; align-items: center; }
  .link:focus-visible { outline: 2px solid var(--pri); outline-offset: 2px; border-radius: 4px; }
  tr.on { background: var(--pri-soft); }
  td .meta { margin-top: 2px; font-size: 12px; }
  @media (max-width: 640px) { .form { grid-template-columns: 1fr; } }
`;

/**
 * Splits comma- or newline-separated text into trimmed, non-empty parts.
 * @param text The text.
 * @param sep Separator.
 */
export function parts(text: string, sep: string | RegExp = ','): string[] {
  return text
    .split(sep)
    .map((s) => s.trim())
    .filter(Boolean);
}

/** FR-14 QA home of a project: test cases (canvas TestCases board: table with TC ids and last result, editor beside it) and test runs. */
@Component({
  selector: 'app-qa',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, RouterLink, Badge, Button, Field, Icon],
  styles: QA_STYLES,
  template: `
    @if (project(); as p) {
      <div class="mut small"><a routerLink="/app/projects">Projects</a> / <a [routerLink]="['/app/projects', p.id]">{{ p.name }}</a></div>
      <div class="page-head">
        <h1>QA</h1>
        <div class="grow"></div>
        @if (canManage()) {
          @if (tab() === 'cases') {
            <button appButton="primary" type="button" (click)="editCase(null)"><app-icon name="plus" [size]="16" />New case</button>
          } @else {
            <button appButton="primary" type="button" (click)="newRun()"><app-icon name="plus" [size]="16" />New run</button>
          }
        }
      </div>
      <div class="seg glass" role="tablist" aria-label="QA" style="margin-bottom:14px">
        <button type="button" role="tab" [attr.aria-selected]="tab() === 'cases'" (click)="tab.set('cases')">Test cases · {{ cases().length }}</button>
        <button type="button" role="tab" [attr.aria-selected]="tab() === 'runs'" (click)="tab.set('runs')">Test runs · {{ runs().length }}</button>
      </div>

      @if (tab() === 'cases') {
        <div class="split">
          <div class="main">
        <div class="row-wrap" style="margin-bottom:10px">
          <label class="label" style="min-width:200px"
            >Suite
            <select appField (change)="suiteFilter.set($any($event.target).value)">
              <option value="">All suites</option>
              @for (s of suites(); track s.id) {
                <option [value]="s.id">{{ s.name }}</option>
              }
            </select>
          </label>
          <label class="label grow">Search <input appField type="search" (input)="search.set($any($event.target).value)" placeholder="Title or tag" /></label>
        </div>
        <section class="box" aria-label="Test cases" style="padding:0;overflow-x:auto">
          @if (shownCases().length) {
            <table class="table">
              <thead><tr><th scope="col">ID</th><th scope="col">Title</th><th scope="col">Linked story</th><th scope="col">Priority</th><th scope="col">Last result</th></tr></thead>
              <tbody>
                @for (c of shownCases(); track c.id) {
                  <tr [class.on]="caseForm()?.id === c.id">
                    <td class="num"><button type="button" class="link num" (click)="editCase(c.id)" [attr.aria-label]="'Open TC-' + c.number + ' ' + c.title"><b>TC-{{ c.number }}</b></button></td>
                    <td data-label="Title">
                      {{ c.title }}
                      <span class="meta">
                        <span>{{ suiteName(c.suiteId) }} · v{{ c.version }} · {{ c.steps }} step{{ c.steps === 1 ? '' : 's' }}</span>
                        @for (t of c.tags; track t) {
                          <app-badge>{{ t }}</app-badge>
                        }
                      </span>
                    </td>
                    <td data-label="Linked story" class="mut">
                      @for (s of c.stories; track s.id) {
                        <a [routerLink]="['/app/tickets', s.key]" [title]="s.title">{{ s.key }}</a>{{ $last ? '' : ', ' }}
                      } @empty {
                        –
                      }
                    </td>
                    <td data-label="Priority">{{ c.priority }}</td>
                    <td data-label="Last result">
                      <app-badge [tone]="c.lastResult ? tone(c.lastResult) : undefined">{{ c.lastResult ? label[c.lastResult] : 'Not run' }}</app-badge>
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          } @else {
            <div class="stack" style="padding:20px">
              <b>No test cases yet.</b>
              <div class="mut">A case lists steps and the expected result. Group cases in suites and tag them to build runs.</div>
            </div>
          }
        </section>
          </div>
        @if (caseForm(); as e) {
          <form class="box form side" [attr.aria-label]="e.id ? 'Edit test case' : 'New test case'" (submit)="$event.preventDefault(); saveCase()">
            <fieldset class="full form" style="all:unset;display:contents" [disabled]="!canManage()">
            <label class="label full">Title <input appField [value]="e.form.title" (input)="patchCase({ title: $any($event.target).value })" maxlength="200" required /></label>
            <label class="label"
              >Suite
              <select appField (change)="pickSuite($any($event.target))">
                <option value="" [selected]="!e.form.suiteId">No suite</option>
                @for (s of suites(); track s.id) {
                  <option [value]="s.id" [selected]="s.id === e.form.suiteId">{{ s.name }}</option>
                }
                <option value="+">New suite…</option>
              </select>
            </label>
            <label class="label"
              >Priority
              <select appField (change)="patchCase({ priority: $any($event.target).value })">
                @for (pr of priorities; track pr) {
                  <option [value]="pr" [selected]="pr === e.form.priority">{{ pr }}</option>
                }
              </select>
            </label>
            <label class="label full">Preconditions <textarea appField rows="2" maxlength="2000" [value]="e.form.preconditions ?? ''" (input)="patchCase({ preconditions: $any($event.target).value || null })"></textarea></label>
            <label class="label full"
              >Steps (one per line)
              <textarea appField rows="5" [value]="e.form.steps.join('\n')" (input)="patchCase({ steps: lines($any($event.target).value) })"></textarea>
            </label>
            <label class="label full">Expected result <textarea appField rows="2" maxlength="2000" [value]="e.form.expected ?? ''" (input)="patchCase({ expected: $any($event.target).value || null })"></textarea></label>
            <label class="label">Tags (comma separated) <input appField [value]="e.form.tags.join(', ')" (change)="patchCase({ tags: split($any($event.target).value) })" placeholder="smoke, login" /></label>
            <label class="label">Stories (keys) <input appField [value]="storyKeys()" (change)="storyKeys.set($any($event.target).value)" [placeholder]="p.key + '-12, ' + p.key + '-14'" /></label>
            </fieldset>
            @if (e.id) {
              <div class="mut small full">Version {{ e.version }}. Saving a change makes version {{ e.version + 1 }}; runs already started keep the version they used.</div>
            }
            <div class="row-wrap full">
              @if (canManage()) {
                <button appButton="primary" type="submit" [disabled]="!e.form.title.trim() || !e.form.steps.length">{{ e.id ? 'Save' : 'Create' }}</button>
              }
              <button appButton="flat" type="button" (click)="caseForm.set(null)">{{ canManage() ? 'Cancel' : 'Close' }}</button>
              @if (e.id && canManage()) {
                <span class="grow"></span>
                <button appButton="danger" type="button" (click)="archive(e.id)">Archive</button>
              }
            </div>
          </form>
        }
        </div>
      } @else {
        @if (runForm(); as f) {
          <form class="box form" aria-label="New test run" (submit)="$event.preventDefault(); saveRun()">
            <label class="label">Name <input appField [value]="f.name" (input)="patchRun({ name: $any($event.target).value })" maxlength="200" required /></label>
            <label class="label">Environment <input appField [value]="f.environment ?? ''" (input)="patchRun({ environment: $any($event.target).value || null })" maxlength="100" placeholder="Staging" /></label>
            <label class="label"
              >Milestone or release
              <select appField (change)="patchRun({ milestoneId: $any($event.target).value || null })">
                <option value="">None</option>
                @for (m of milestones(); track m.id) {
                  <option [value]="m.id">{{ m.name }}</option>
                }
              </select>
            </label>
            <label class="label"
              >Assignee
              <select appField (change)="patchRun({ assigneeUserId: $any($event.target).value || null })">
                <option value="">Nobody</option>
                @for (m of members(); track m.id) {
                  @if (m.userId) {
                    <option [value]="m.userId">{{ m.name }}</option>
                  }
                }
              </select>
            </label>
            <div class="full stack" style="gap:6px">
              <span class="mut small" id="pick">Cases: pick suites and/or tags (none = every case)</span>
              <div class="checks" role="group" aria-labelledby="pick">
                @for (s of suites(); track s.id) {
                  <label><input type="checkbox" [checked]="f.suiteIds.includes(s.id)" (change)="toggleSuite(s.id)" />{{ s.name }}</label>
                }
              </div>
              <input appField [value]="f.tags.join(', ')" (change)="patchRun({ tags: split($any($event.target).value) })" aria-label="Tags" placeholder="Tags, e.g. smoke" />
            </div>
            <div class="row-wrap full">
              <button appButton="primary" type="submit" [disabled]="!f.name.trim()">Start run</button>
              <button appButton="flat" type="button" (click)="runForm.set(null)">Cancel</button>
            </div>
          </form>
        }
        <section class="box rows" aria-label="Test runs">
          @for (r of runs(); track r.id) {
            <a class="r" [routerLink]="['/app/projects', p.id, 'qa', 'runs', r.id]">
              <b>{{ r.name }}</b>
              <span class="num"><b>{{ rate(r) }}</b>&ngsp;<span class="mut small">pass</span></span>
              <span class="meta">
                <span>{{ r.createdAt | date: 'd MMM yyyy' }}</span>
                @if (r.environment) {
                  <span>{{ r.environment }}</span>
                }
                <span>{{ r.progress.passed }} passed · {{ r.progress.failed }} failed · {{ r.progress.notRun }} not run</span>
              </span>
              <span class="bar" style="width:120px" aria-hidden="true">
                <span class="p" [style.flex]="r.progress.passed"></span><span class="f" [style.flex]="r.progress.failed"></span><span class="b" [style.flex]="r.progress.blocked"></span
                ><span class="s" [style.flex]="r.progress.skipped"></span><span [style.flex]="r.progress.notRun"></span>
              </span>
            </a>
          } @empty {
            <div class="stack" style="padding:20px">
              <b>No test runs yet.</b>
              <div class="mut">A run copies the picked cases so testers can pass or fail each one.</div>
            </div>
          }
        </section>
      }
    } @else if (error()) {
      <div class="alert" role="alert">{{ error() }}</div>
    } @else {
      <div class="mut">Loading…</div>
    }
  `,
})
export class Qa {
  /** Project id (route param). */
  readonly id = input.required<string>();
  /** Projects API client. */
  private readonly projectsApi = inject(ProjectsApi);
  /** QA API client. */
  private readonly api = inject(QaApi);
  /** Opens dialogs. */
  private readonly overlays = inject(Overlays);
  /** Milestones API client. */
  private readonly milestonesApi = inject(MilestonesApi);
  /** Tickets API client (story keys → ids). */
  private readonly tickets = inject(TicketsApi);
  /** Router, for navigation. */
  private readonly router = inject(Router);
  /** Shows toast messages. */
  private readonly toasts = inject(Toasts);
  /** The project; null while loading. */
  protected readonly project = signal<Project | null>(null);
  /** Error text; null when none. */
  protected readonly error = signal<string | null>(null);
  /** Shown tab. */
  protected readonly tab = signal<'cases' | 'runs'>('cases');
  /** Suites. */
  protected readonly suites = signal<Suite[]>([]);
  /** Live cases. */
  protected readonly cases = signal<CaseRow[]>([]);
  /** Runs. */
  protected readonly runs = signal<RunRow[]>([]);
  /** Milestones (for a new run). */
  protected readonly milestones = signal<Milestone[]>([]);
  /** Project members (for a new run). */
  protected readonly members = signal<ProjectMember[]>([]);
  /** Suite filter ('' = all). */
  protected readonly suiteFilter = signal('');
  /** Search text. */
  protected readonly search = signal('');
  /** Open case editor; id null = new. */
  protected readonly caseForm = signal<{ id: string | null; version: number; form: CaseForm } | null>(null);
  /** Story keys typed in the editor. */
  protected readonly storyKeys = signal('');
  /** Result labels ("Not run", "Passed" …). */
  protected readonly label = RESULT_LABEL;
  /** Badge tone of a result. */
  protected readonly tone = resultTone;
  /** Open run form. */
  protected readonly runForm = signal<RunForm | null>(null);
  /** Priority options. */
  protected readonly priorities = PRIORITIES;
  /** Pass rate text. */
  protected readonly rate = (r: RunRow) => passRateText(r.progress);
  /** Comma split. */
  protected readonly split = (t: string) => parts(t);
  /** Line split. */
  protected readonly lines = (t: string) => parts(t, /\n/);
  /** True when the user creates and edits cases and runs (same rule as the server). */
  protected readonly canManage = computed(() => this.project()?.permissions.includes('qa.manage') ?? false);
  /** Cases after suite filter and search. */
  protected readonly shownCases = computed(() => {
    const q = this.search().trim().toLowerCase();
    return this.cases().filter(
      (c) => (!this.suiteFilter() || c.suiteId === this.suiteFilter()) && (!q || c.title.toLowerCase().includes(q) || c.tags.some((t) => t.toLowerCase().includes(q))),
    );
  });

  /** Loads when the project changes. */
  constructor() {
    effect(() => void this.load(this.id()));
  }

  /**
   * Suite name of a case.
   * @param id Suite id.
   */
  protected suiteName(id: string | null): string {
    return this.suites().find((s) => s.id === id)?.name ?? 'No suite';
  }

  /**
   * Opens the editor for a case, or a new one.
   * @param id The case; null for new.
   */
  protected async editCase(id: string | null): Promise<void> {
    if (!id) {
      this.storyKeys.set('');
      this.caseForm.set({
        id: null,
        version: 1,
        form: { title: '', suiteId: this.suiteFilter() || null, preconditions: null, steps: [], expected: null, priority: 'Medium', tags: [], storyIds: [] },
      });
      return;
    }
    try {
      const c = await this.api.getCase(this.id(), id);
      this.storyKeys.set(c.stories.map((s) => s.key).join(', '));
      this.caseForm.set({
        id,
        version: c.version,
        form: { title: c.title, suiteId: c.suiteId, preconditions: c.preconditions, steps: c.steps, expected: c.expected, priority: c.priority, tags: c.tags, storyIds: c.stories.map((s) => s.id) },
      });
    } catch (e) {
      this.toasts.show(problem(e).title);
    }
  }

  /**
   * Changes editor values.
   * @param values Changed fields.
   */
  protected patchCase(values: Partial<CaseForm>): void {
    this.caseForm.update((e) => (e ? { ...e, form: { ...e.form, ...values } } : e));
  }

  /**
   * Picks a suite, or makes a new one ("+").
   * @param select The box; its value is a suite id, '' or '+'.
   */
  protected async pickSuite(select: HTMLSelectElement): Promise<void> {
    if (select.value !== '+') {
      this.patchCase({ suiteId: select.value || null });
      return;
    }
    select.value = this.caseForm()?.form.suiteId ?? ''; // Cancel leaves the suite as it was
    const name = await ask(this.overlays, { title: 'New suite', label: 'Name', value: '', confirm: 'Create suite' });
    if (typeof name !== 'string') return;
    try {
      const s = await this.api.addSuite(this.id(), name);
      this.suites.update((l) => [...l, s].sort((a, b) => a.name.localeCompare(b.name)));
      this.patchCase({ suiteId: s.id });
    } catch (e) {
      this.toasts.show(problem(e).title);
    }
  }

  /** Creates or saves the case (story keys resolved to ids first). */
  protected async saveCase(): Promise<void> {
    const e = this.caseForm()!;
    try {
      const storyIds = await Promise.all(parts(this.storyKeys()).map(async (k) => (await this.tickets.get(k.toUpperCase())).id));
      await this.api.saveCase(this.id(), e.id, { ...e.form, storyIds });
      this.caseForm.set(null);
      this.cases.set(await this.api.cases(this.id()));
    } catch (err) {
      this.toasts.show(problem(err).status === 404 ? 'A story key was not found.' : problem(err).title);
    }
  }

  /**
   * Archives a case.
   * @param id The case.
   */
  protected async archive(id: string): Promise<void> {
    if (!(await ask(this.overlays, { title: 'Archive this case?', body: 'Runs that used it keep their copy.', confirm: 'Archive', danger: true }))) return;
    try {
      await this.api.archiveCase(this.id(), id);
      this.caseForm.set(null);
      this.cases.set(await this.api.cases(this.id()));
    } catch (e) {
      this.toasts.show(problem(e).title);
    }
  }

  /** Opens the new-run form (loads milestones and members once). */
  protected async newRun(): Promise<void> {
    this.runForm.set({ name: '', milestoneId: null, environment: null, assigneeUserId: null, suiteIds: [], tags: [] });
    if (!this.members().length) {
      const [m, people] = await Promise.all([this.milestonesApi.list(this.id()), this.projectsApi.members(this.id())]);
      this.milestones.set(m.filter((x) => x.status !== 'Done' && x.status !== 'Released'));
      this.members.set(people.filter((x) => !x.pending));
    }
  }

  /**
   * Changes run form values.
   * @param values Changed fields.
   */
  protected patchRun(values: Partial<RunForm>): void {
    this.runForm.update((f) => (f ? { ...f, ...values } : f));
  }

  /**
   * Adds or removes a suite from the run.
   * @param id Suite id.
   */
  protected toggleSuite(id: string): void {
    this.runForm.update((f) => (f ? { ...f, suiteIds: f.suiteIds.includes(id) ? f.suiteIds.filter((x) => x !== id) : [...f.suiteIds, id] } : f));
  }

  /** Starts the run and opens it. */
  protected async saveRun(): Promise<void> {
    try {
      const r = await this.api.addRun(this.id(), this.runForm()!);
      await this.router.navigate(['/app/projects', this.id(), 'qa', 'runs', r.id]);
    } catch (e) {
      this.toasts.show(problem(e).title);
    }
  }

  /**
   * Loads the project, suites, cases and runs.
   * @param id The project id.
   */
  private async load(id: string): Promise<void> {
    try {
      const [p, suites, cases, runs] = await Promise.all([this.projectsApi.get(id), this.api.suites(id), this.api.cases(id), this.api.runs(id)]);
      this.project.set(p);
      this.suites.set(suites);
      this.cases.set(cases);
      this.runs.set(runs);
    } catch (e) {
      this.error.set(problem(e).status === 404 ? 'This project doesn’t exist or you don’t have access.' : problem(e).title);
    }
  }
}
