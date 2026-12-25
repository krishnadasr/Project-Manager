import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { problem } from '../../core/api/api';
import { Badge } from '../../shared/ui/avatar-badge';
import { ask } from '../../shared/ui/ask-dialog';
import { Button, Field } from '../../shared/ui/button';
import { Overlays } from '../../shared/ui/overlays';
import { Toasts } from '../../shared/ui/toast';
import { DriveApi } from '../drive/drive.api';
import { Project, ProjectsApi } from '../projects/projects.api';
import { TicketPanel } from '../tickets/ticket-panel';
import { QA_STYLES } from './qa';
import { RESULT_ACTIONS, RESULT_LABEL, Readiness as ReadinessData, ResultStatus, Run, RunResult, QaApi, VERDICT_LABEL, passRateText, resultTone } from './qa.api';

/** FR-14.3 Test run: progress, then each case with pass / fail / blocked / skip, a note, files and failed → bug. Mobile: one column. */
@Component({
  selector: 'app-qa-run',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, RouterLink, Badge, Button, Field],
  styles:
    QA_STYLES +
    `
    .sum { display: grid; grid-template-columns: repeat(auto-fit, minmax(110px, 1fr)); gap: 12px; padding: 16px; }
    .sum b { font-size: 22px; display: block; }
    .case { padding: 0; }
    .case + .case { margin-top: 10px; }
    .head { all: unset; box-sizing: border-box; cursor: pointer; width: 100%; display: grid; grid-template-columns: 1fr auto; gap: 4px 12px; padding: 12px 16px; }
    .head:focus-visible { outline: 2px solid var(--pri); outline-offset: -2px; }
    .body { padding: 0 16px 14px; display: flex; flex-direction: column; gap: 10px; }
    ol { margin: 0; padding-left: 20px; display: flex; flex-direction: column; gap: 4px; }
    .acts { display: flex; flex-wrap: wrap; gap: 6px; }
    .acts button[aria-pressed='true'] { outline: 2px solid var(--pri); outline-offset: 1px; }
    .files { display: flex; flex-wrap: wrap; gap: 6px; font-size: 13px; }
    @media (max-width: 640px) { .acts button { flex: 1 1 40%; min-height: 44px; } }
  `,
  template: `
    @if (run(); as r) {
      <div class="mut small"><a [routerLink]="['/app/projects', id(), 'qa']">QA</a> / Test runs</div>
      <div class="page-head">
        <h1>{{ r.name }}</h1>
        @if (r.environment) {
          <app-badge>{{ r.environment }}</app-badge>
        }
        @if (r.finishedAt) {
          <app-badge tone="ok">Finished {{ r.finishedAt | date: 'd MMM' }}</app-badge>
        } @else if (canManage()) {
          <button appButton="primary" type="button" (click)="finish()">Finish run</button>
        }
      </div>
      <section class="box sum" aria-label="Progress">
        <div><b class="num">{{ rate() }}</b><span class="mut small">Pass rate</span></div>
        <div><b class="num">{{ r.progress.passed }}</b><span class="mut small">Passed</span></div>
        <div><b class="num">{{ r.progress.failed }}</b><span class="mut small">Failed</span></div>
        <div><b class="num">{{ r.progress.blocked }}</b><span class="mut small">Blocked</span></div>
        <div><b class="num">{{ r.progress.skipped }}</b><span class="mut small">Skipped</span></div>
        <div><b class="num">{{ r.progress.notRun }}</b><span class="mut small">Not run</span></div>
        <div style="grid-column:1 / -1" class="mut small">Pass rate = passed ÷ (total − skipped). {{ r.createdAt | date: 'd MMM yyyy' }}{{ assignee() ? ' · ' + assignee() : '' }}</div>
      </section>
      <div style="margin-top:14px">
        @for (x of r.results; track x.id) {
          <section class="box case" [attr.aria-label]="x.title">
            <button type="button" class="head" [attr.aria-expanded]="open() === x.id" (click)="open.set(open() === x.id ? null : x.id)">
              <b>{{ x.title }}</b>
              <app-badge [tone]="tone(x.status)">{{ label[x.status] }}</app-badge>
              <span class="meta">
                <span>v{{ x.caseVersion }}</span>
                <span>{{ x.priority }}</span>
                @for (s of x.stories; track s.id) {
                  <span>{{ s.key }}</span>
                }
                @if (x.byName) {
                  <span>{{ x.byName }} · {{ x.at | date: 'd MMM, HH:mm' }}</span>
                }
              </span>
            </button>
            @if (open() === x.id) {
              <div class="body">
                @if (x.preconditions) {
                  <div><span class="mut small">Preconditions</span><br />{{ x.preconditions }}</div>
                }
                <ol>
                  @for (s of x.steps; track $index) {
                    <li>{{ s }}</li>
                  }
                </ol>
                @if (x.expected) {
                  <div><span class="mut small">Expected</span><br />{{ x.expected }}</div>
                }
                @if (canRecord()) {
                  <label class="label"
                    >Note (actual result)
                    <textarea appField rows="2" maxlength="2000" [value]="notes()[x.id] ?? x.comment ?? ''" (input)="note(x.id, $any($event.target).value)"></textarea>
                  </label>
                  <div class="acts" role="group" aria-label="Result">
                    @for (a of actions; track a.status) {
                      <button appButton type="button" [attr.aria-pressed]="x.status === a.status" (click)="set(x, a.status)">{{ a.label }}</button>
                    }
                    @if (x.status !== 'NotRun') {
                      <button appButton="flat" type="button" (click)="set(x, 'NotRun')">Reset</button>
                    }
                  </div>
                } @else if (x.comment) {
                  <div><span class="mut small">Note</span><br />{{ x.comment }}</div>
                }
                <div class="files">
                  @for (f of x.fileIds; track f; let i = $index) {
                    <a [href]="fileUrl(f)" target="_blank" rel="noopener">Attachment {{ i + 1 }}</a>
                  }
                  @if (canRecord()) {
                    <label appButton="flat" style="cursor:pointer">Attach file<input type="file" hidden (change)="attach(x, $any($event.target))" /></label>
                  }
                </div>
                @if (x.bug; as b) {
                  <div>Bug <button appButton="flat" type="button" (click)="openTicket(b.key)">{{ b.key }}</button></div>
                } @else if (x.status === 'Failed' && canManage()) {
                  <div><button appButton="primary" type="button" (click)="fileBug(x)">Create bug</button> <span class="mut small">Prefilled with steps, expected and your note; linked to the stories.</span></div>
                }
              </div>
            }
          </section>
        } @empty {
          <section class="box stack" style="padding:20px"><b>This run has no cases.</b></section>
        }
      </div>
    } @else if (error()) {
      <div class="alert" role="alert">{{ error() }}</div>
    } @else {
      <div class="mut">Loading…</div>
    }
  `,
})
export class QaRun {
  /** Project id (route param). */
  readonly id = input.required<string>();
  /** Run id (route param). */
  readonly runId = input.required<string>();
  /** QA API client. */
  private readonly api = inject(QaApi);
  /** Projects API client. */
  private readonly projects = inject(ProjectsApi);
  /** Drive API (attachments). */
  private readonly drive = inject(DriveApi);
  /** Opens the ticket side panel. */
  private readonly overlays = inject(Overlays);
  /** Shows toast messages. */
  private readonly toasts = inject(Toasts);
  /** The project; null while loading. */
  private readonly project = signal<Project | null>(null);
  /** The run; null while loading. */
  protected readonly run = signal<Run | null>(null);
  /** Error text; null when none. */
  protected readonly error = signal<string | null>(null);
  /** Open result. */
  protected readonly open = signal<string | null>(null);
  /** Unsaved notes by result id. */
  protected readonly notes = signal<Record<string, string>>({});
  /** Result buttons. */
  protected readonly actions = RESULT_ACTIONS;
  /** Status labels. */
  protected readonly label = RESULT_LABEL;
  /** Status → tone. */
  protected readonly tone = resultTone;
  /** True when the user records results (same rule as the server). */
  protected readonly canManage = computed(() => this.project()?.permissions.includes('qa.manage') ?? false);
  /** Results can change only until the run is finished. */
  protected readonly canRecord = computed(() => this.canManage() && !this.run()?.finishedAt);
  /** Pass rate text. */
  protected readonly rate = computed(() => (this.run() ? passRateText(this.run()!.progress) : '—'));
  /** Assignee name. */
  protected readonly assignee = computed(() => {
    const r = this.run();
    return r?.people.find((p) => p.userId === r.assigneeUserId)?.name ?? null;
  });

  /** Loads when the ids change. */
  constructor() {
    effect(() => void this.load(this.id(), this.runId()));
  }

  /**
   * Keeps a typed note until the result is saved.
   * @param id Result id.
   * @param text The note.
   */
  protected note(id: string, text: string): void {
    this.notes.update((n) => ({ ...n, [id]: text }));
  }

  /** Finish run: locks the results; cases still Not run stay so (they count against the pass rate). */
  protected async finish(): Promise<void> {
    const left = this.run()?.progress.notRun ?? 0;
    if (left && !(await ask(this.overlays, { title: 'Finish this run?', body: `${left} case${left === 1 ? ' is' : 's are'} not run yet and will stay Not run.`, confirm: 'Finish run' }))) {
      return;
    }

    try {
      await this.api.finishRun(this.id(), this.runId());
      await this.load(this.id(), this.runId());
    } catch (e) {
      this.toasts.show(problem(e).title);
    }
  }

  /**
   * Saves a result with its note; opens the next not-run case.
   * @param x The result.
   * @param status New status.
   */
  protected async set(x: RunResult, status: ResultStatus): Promise<void> {
    try {
      await this.api.setResult(this.id(), this.runId(), x.id, { status, comment: this.notes()[x.id] ?? x.comment, fileIds: x.fileIds });
      await this.load(this.id(), this.runId());
      if (status === 'Passed' || status === 'Skipped') {
        this.open.set(this.run()?.results.find((r) => r.status === 'NotRun')?.id ?? null);
      }
    } catch (e) {
      this.toasts.show(problem(e).title);
    }
  }

  /**
   * Uploads a screenshot or log to the project Drive and adds it to the result.
   * @param x The result.
   * @param input The file input.
   */
  protected async attach(x: RunResult, input: HTMLInputElement): Promise<void> {
    const file = input.files?.[0];
    input.value = '';
    if (!file) return;
    try {
      const f = await this.drive.upload(this.id(), file, { folderId: null }, () => undefined, new AbortController().signal);
      await this.api.setResult(this.id(), this.runId(), x.id, { status: x.status, comment: this.notes()[x.id] ?? x.comment, fileIds: [...x.fileIds, f.id] });
      await this.load(this.id(), this.runId());
    } catch (e) {
      this.toasts.show(problem(e).title);
    }
  }

  /**
   * Link to an attached file.
   * @param fileId The file.
   */
  protected fileUrl(fileId: string): string {
    return this.drive.contentUrl(this.id(), fileId);
  }

  /**
   * Creates the prefilled bug and opens it.
   * @param x The failed result.
   */
  protected async fileBug(x: RunResult): Promise<void> {
    try {
      if (this.notes()[x.id] !== undefined) await this.set(x, 'Failed');
      const bug = await this.api.fileBug(this.id(), this.runId(), x.id);
      await this.load(this.id(), this.runId());
      this.openTicket(bug.key);
    } catch (e) {
      this.toasts.show(problem(e).title);
    }
  }

  /**
   * Opens a ticket in the side panel.
   * @param key Ticket key.
   */
  protected openTicket(key: string): void {
    this.overlays.openSidePanel(TicketPanel, { key }, `Ticket ${key}`);
  }

  /**
   * Loads the run (and the project once, for permissions).
   * @param projectId The project.
   * @param runId The run.
   */
  private async load(projectId: string, runId: string): Promise<void> {
    try {
      const [p, r] = await Promise.all([this.project()?.id === projectId ? this.project()! : this.projects.get(projectId), this.api.run(projectId, runId)]);
      this.project.set(p);
      this.run.set(r);
      if (this.open() === null) this.open.set(r.results.find((x) => x.status === 'NotRun')?.id ?? null);
    } catch (e) {
      this.error.set(problem(e).status === 404 ? 'This run doesn’t exist or you don’t have access.' : problem(e).title);
    }
  }
}

/** FR-14.5 Release readiness of a milestone: open bugs by severity, latest run's pass rate, stories not verified, verdict. */
@Component({
  selector: 'app-readiness',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, RouterLink, Badge],
  styles: `
    .grid { display: grid; gap: 12px; grid-template-columns: repeat(auto-fit, minmax(220px, 1fr)); }
    .card { padding: 16px; display: flex; flex-direction: column; gap: 6px; }
    .big { font-size: 28px; font-weight: 700; }
    .sev { display: grid; grid-template-columns: 1fr auto; gap: 4px 12px; font-size: 14px; }
    .hot { color: var(--block); font-weight: 600; }
    .verdict { padding: 16px; display: flex; flex-wrap: wrap; gap: 10px; align-items: center; margin-bottom: 12px; }
  `,
  template: `
    @if (data(); as d) {
      @if (embedded()) {
        <h2 style="margin:0 0 10px">{{ d.milestone.name }} readiness</h2>
      } @else {
        <div class="mut small"><a [routerLink]="['/app/projects', id(), 'milestones', milestoneId()]">{{ d.milestone.name }}</a> / Release readiness</div>
        <div class="page-head"><h1>Release readiness</h1></div>
      }
      <section class="box verdict" aria-label="Verdict">
        <app-badge [tone]="d.verdict === 'Ready' ? 'ok' : d.verdict === 'AtRisk' ? 'watch' : 'block'">{{ verdictLabel[d.verdict] }}</app-badge>
        <span class="mut small"
          >Ready: no critical or high bugs open and pass rate ≥ {{ d.thresholds.atRiskBelow }}%. At risk: high bugs open or pass rate {{ d.thresholds.notReadyBelow }}–{{ d.thresholds.atRiskBelow }}%. Not ready: a
          critical bug open, pass rate under {{ d.thresholds.notReadyBelow }}% or no test run yet.</span
        >
      </section>
      <div class="grid">
        <section class="box card" aria-label="Open bugs">
          <span class="mut small">Open bugs by severity</span>
          <div class="sev">
            @for (s of severities; track s) {
              <span>{{ s === 'None' ? 'No severity' : s }}</span><b class="num" [class.hot]="(s === 'Critical' || s === 'Blocker') && d.openBugs[s]">{{ d.openBugs[s] ?? 0 }}</b>
            }
          </div>
        </section>
        <section class="box card" aria-label="Latest test run">
          <span class="mut small">Latest test run</span>
          @if (d.latestRun; as r) {
            <span class="big num">{{ rate(d) }}</span>
            <a [routerLink]="['/app/projects', id(), 'qa', 'runs', r.id]">{{ r.name }}</a>
            <span class="mut small">{{ r.progress.passed }}/{{ r.progress.total - r.progress.skipped }} passed · {{ r.createdAt | date: 'd MMM' }}</span>
          } @else {
            <span class="big">—</span>
            <span class="mut small">No run for this milestone yet. <a [routerLink]="['/app/projects', id(), 'qa']">Start one</a>.</span>
          }
        </section>
        <section class="box card" aria-label="Stories">
          <span class="mut small">Stories not verified</span>
          <span class="big num">{{ d.storiesNotVerified }}</span>
          <span class="mut small">of {{ d.stories }} stories</span>
        </section>
        <section class="box card" aria-label="Open pull requests">
          <span class="mut small">Open pull requests</span>
          <span class="big num">{{ d.openPrs }}</span>
          <span class="mut small">linked to this release's tickets</span>
        </section>
      </div>
    } @else if (error()) {
      <div class="alert" role="alert">{{ error() }}</div>
    } @else {
      <div class="mut">Loading…</div>
    }
  `,
})
export class Readiness {
  /** Project id (route param). */
  readonly id = input.required<string>();
  /** Milestone id (route param). */
  readonly milestoneId = input.required<string>();
  /** Inside the Releases list (canvas Releases board): an h2 instead of the page header. */
  readonly embedded = input(false);
  /** QA API client. */
  private readonly api = inject(QaApi);
  /** The numbers; null while loading. */
  protected readonly data = signal<ReadinessData | null>(null);
  /** Error text; null when none. */
  protected readonly error = signal<string | null>(null);
  /** Severity rows, worst first. */
  protected readonly severities = ['Blocker', 'Critical', 'Major', 'Minor', 'None'];
  /** Verdict labels. */
  protected readonly verdictLabel = VERDICT_LABEL;
  /** Pass rate text. */
  protected readonly rate = (d: ReadinessData) => passRateText(d.latestRun!.progress);

  /** Loads when the ids change. */
  constructor() {
    effect(() => {
      const [p, m] = [this.id(), this.milestoneId()];
      this.api.readiness(p, m).then(
        (d) => this.data.set(d),
        (e) => this.error.set(problem(e).status === 404 ? 'This milestone doesn’t exist or you don’t have access.' : problem(e).title),
      );
    });
  }
}
