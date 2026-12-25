import { ChangeDetectionStrategy, Component, effect, inject, input, signal } from '@angular/core';
import { ActivatedRoute } from '@angular/router';
import { problem } from '../../core/api/api';
import { Badge } from '../../shared/ui/avatar-badge';
import { ask } from '../../shared/ui/ask-dialog';
import { Button, Field } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { Overlays } from '../../shared/ui/overlays';
import { Toasts } from '../../shared/ui/toast';
import { AvailableRepo, GitApi, GitAutomation, GitStatus } from './git.api';

/** What the install callback says, shown once as a toast. */
const RESULT: Record<string, string> = {
  connected: 'GitHub is connected. Pick the repos for this project.',
  denied: 'GitHub said your account can’t see that installation.',
  'other-org': 'That GitHub installation is already used by another organization.',
  cancelled: 'GitHub setup was cancelled.',
};

/** Git hosts on the canvas Integrations board; only GitHub this week (FR-15.1). */
const LATER = ['GitLab', 'Azure DevOps'];

/** Project settings → Integrations (FR-15.1, FR-15.4). Connect / repos / rules: PM, Org Owner, Org Admin (server-checked). */
@Component({
  selector: 'app-integrations-tab',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Badge, Button, Field, Icon],
  styles: `
    .providers { display: grid; grid-template-columns: repeat(auto-fill, minmax(220px, 1fr)); gap: 12px; }
    .provider { display: flex; flex-direction: column; gap: 6px; }
    .repo { display: flex; align-items: center; gap: 10px; min-height: 44px; border-bottom: 1px solid var(--line); }
    .repo:last-child { border-bottom: 0; }
    .rule { display: flex; align-items: flex-start; gap: 10px; min-height: 44px; padding: 6px 0; }
    .rule input { margin-top: 3px; width: 18px; height: 18px; accent-color: var(--pri); }
    .rule-row { display: flex; align-items: center; gap: 12px; flex-wrap: wrap; border-bottom: 1px solid var(--line); }
    .rule-row:last-of-type { border-bottom: 0; }
    .rule-row .rule { flex: 1 1 260px; }
    .rule-row select { flex: 0 1 200px; min-width: 0; }
    .pick { display: flex; gap: 8px; flex-wrap: wrap; }
    .pick select { flex: 1 1 220px; min-width: 0; }
  `,
  template: `
    <div class="stack" style="max-width:820px">
      <div class="providers">
        <section class="card provider">
          <div class="row-wrap"><app-icon name="git" /><b class="grow">GitHub</b>
            @if (s()?.installations?.length) { <app-badge tone="ok">Connected</app-badge> }
          </div>
          <div class="mut small">Links branches, commits, pull requests and builds to tickets by key. Read-only.</div>
          @if (s(); as st) {
            @if (!st.configured) {
              <div class="mut small">Not set up on this server yet.</div>
            } @else if (st.canManage) {
              <button appButton="primary" type="button" style="align-self:start" [disabled]="busy()" (click)="connect()">
                {{ st.installations.length ? 'Add GitHub account' : 'Connect GitHub' }}
              </button>
            }
          }
        </section>
        @for (name of later; track name) {
          <section class="card provider">
            <div class="row-wrap"><app-icon name="git" /><b class="grow">{{ name }}</b><app-badge>Later</app-badge></div>
            <div class="mut small">Coming after GitHub.</div>
          </section>
        }
      </div>

      @if (s(); as st) {
        @if (st.installations.length || st.repos.length) {
          <section class="card stack">
            <h2>Repositories</h2>
            @for (r of st.repos; track r.id) {
              <div class="repo">
                <a class="grow" [href]="r.url" target="_blank" rel="noopener">{{ r.fullName }}</a>
                @if (st.canManage) {
                  <button appButton type="button" [attr.aria-label]="'Unlink ' + r.fullName" (click)="unlink(r.id, r.fullName)"><app-icon name="close" /></button>
                }
              </div>
            } @empty {
              <div class="mut small">No repos linked yet.</div>
            }
            @if (st.canManage && st.installations.length) {
              @if (available(); as list) {
                <div class="pick">
                  <label class="sr-only" for="git-repo">Repository</label>
                  <select id="git-repo" appField #pick>
                    @for (a of list; track a.externalId) { <option [value]="a.externalId">{{ a.fullName }}</option> }
                  </select>
                  <button appButton="primary" type="button" [disabled]="!list.length || busy()" (click)="link(pick.value)">Link repo</button>
                </div>
                @if (!list.length) { <div class="mut small">Every repo the app can see is linked. Add more repos to the installation on GitHub.</div> }
              } @else {
                <button appButton type="button" style="align-self:start" [disabled]="busy()" (click)="loadAvailable()">Add a repo</button>
              }
            }
          </section>
        }

        <section class="card stack">
          <h2>Automation</h2>
          <div class="mut small">Moves tickets forward only, as “GitHub”, following the workflow. Shown in History.</div>
          @for (r of rules; track r.key) {
            <div class="rule-row">
              <label class="rule">
                <input type="checkbox" [checked]="st.automation[r.key]" [disabled]="!st.canManage || busy()" (change)="save(r.key, $any($event.target).checked)" />
                <span><b>{{ r.label }} →</b><br /><span class="mut small">{{ r.hint }}</span></span>
              </label>
              <label class="sr-only" [for]="'git-target-' + r.key">{{ r.label }}: target status</label>
              <select appField [id]="'git-target-' + r.key" [value]="st.automation[r.target] ?? ''" [disabled]="!st.canManage || busy()"
                (change)="save(r.target, $any($event.target).value || null)">
                <option value="">Not set</option>
                @for (s of st.statuses; track s.id) { <option [value]="s.id" [selected]="s.id === st.automation[r.target]">{{ s.name }}</option> }
              </select>
              @if (st.automation[r.key] && !st.automation[r.target]) { <app-badge tone="risk">Not set: this rule does nothing</app-badge> }
            </div>
          }
          @if (!st.canManage) { <div class="mut small">A Project Manager or Org Admin can change these.</div> }
        </section>
      } @else if (error()) {
        <div class="alert" role="alert">{{ error() }}</div>
      }
    </div>
  `,
})
export class IntegrationsTab {
  /** The project. */
  readonly projectId = input.required<string>();

  private readonly overlays = inject(Overlays);
  private readonly api = inject(GitApi);
  private readonly toasts = inject(Toasts);
  private readonly route = inject(ActivatedRoute);

  /** Loaded state. */
  protected readonly s = signal<GitStatus | null>(null);
  /** Repos to pick from (loaded on demand: it asks GitHub). */
  protected readonly available = signal<AvailableRepo[] | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly later = LATER;
  protected readonly rules: { key: 'prOpened' | 'prMerged' | 'branchCreated'; target: 'prOpenedStatusId' | 'prMergedStatusId' | 'branchStatusId'; label: string; hint: string }[] = [
    { key: 'prOpened', target: 'prOpenedStatusId', label: 'Pull request opened', hint: 'Not for draft pull requests. Default: In review.' },
    { key: 'prMerged', target: 'prMergedStatusId', label: 'Pull request merged', hint: 'When all its open pull requests are merged. Default: Ready for QA.' },
    { key: 'branchCreated', target: 'branchStatusId', label: 'First branch', hint: 'Optional. Default: In progress.' },
  ];

  constructor() {
    effect(() => void this.load(this.projectId()));
    const result = this.route.snapshot.queryParamMap.get('github');
    if (result && RESULT[result]) {
      this.toasts.show(RESULT[result]);
    }
  }

  /** Opens GitHub's install page. */
  protected async connect(): Promise<void> {
    await this.run(async () => {
      location.assign((await this.api.connect(this.projectId())).url);
    });
  }

  /** Loads the repos the installation can see. */
  protected async loadAvailable(): Promise<void> {
    await this.run(async () => this.available.set(await this.api.available(this.projectId())));
  }

  /**
   * Links the picked repo.
   * @param externalId Repo id on GitHub.
   */
  protected async link(externalId: string): Promise<void> {
    const repo = this.available()?.find((a) => a.externalId === externalId);
    if (repo) {
      await this.run(async () => {
        await this.api.link(this.projectId(), repo);
        this.available.update((l) => l?.filter((a) => a !== repo) ?? null);
        await this.load(this.projectId());
      });
    }
  }

  /**
   * Unlinks a repo after a confirm.
   * @param repoId The linked repo.
   * @param name Its name, for the confirm.
   */
  protected async unlink(repoId: string, name: string): Promise<void> {
    if (await ask(this.overlays, { title: `Unlink ${name}?`, body: 'Its branches and pull requests stop showing on this project’s tickets.', confirm: 'Unlink', danger: true })) {
      await this.run(async () => {
        await this.api.unlink(this.projectId(), repoId);
        this.available.set(null);
        await this.load(this.projectId());
      });
    }
  }

  /**
   * Saves one change to the rules (on/off or a target status).
   * @param key The rule or its target.
   * @param value New value.
   */
  protected async save<K extends keyof GitAutomation>(key: K, value: GitAutomation[K]): Promise<void> {
    const change = { [key]: value } as Partial<GitAutomation>;
    const st = this.s();
    if (st) {
      await this.run(async () => {
        const automation = await this.api.setAutomation(this.projectId(), { ...st.automation, ...change });
        this.s.set({ ...st, automation });
      });
    }
  }

  private async load(projectId: string): Promise<void> {
    try {
      this.s.set(await this.api.status(projectId));
    } catch (e) {
      this.error.set(problem(e).title);
    }
  }

  private async run(work: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    try {
      await work();
    } catch (e) {
      this.toasts.show(problem(e).title);
    } finally {
      this.busy.set(false);
    }
  }
}
