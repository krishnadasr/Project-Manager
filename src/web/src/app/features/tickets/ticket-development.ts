import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { Badge } from '../../shared/ui/avatar-badge';
import { Icon } from '../../shared/ui/icon';
import { BuildState, Development, GitApi } from '../projects/git.api';

/** Badge tone and label of a build. */
export const BUILD: Record<Exclude<BuildState, null>, { tone: 'ok' | 'block' | 'watch'; label: string }> = {
  passed: { tone: 'ok', label: 'Build passed' },
  failed: { tone: 'block', label: 'Build failed' },
  running: { tone: 'watch', label: 'Build running' },
};

/**
 * A duration between two stamps: "3d 4h", "5h 10m", "12m"; "in progress" when only the start is known; null before it starts.
 * @param from Start (ISO).
 * @param to End (ISO) or null.
 */
export function span(from: string | null, to: string | null): string | null {
  if (!from) {
    return null;
  }

  if (!to) {
    return 'in progress';
  }

  const minutes = Math.max(0, Math.round((Date.parse(to) - Date.parse(from)) / 60000));
  const [d, h, m] = [Math.floor(minutes / 1440), Math.floor((minutes % 1440) / 60), minutes % 60];
  return d ? `${d}d ${h}h` : h ? `${h}h ${m}m` : `${m}m`;
}

/** Ticket panel → Development (FR-15.3): branches, PRs, last 10 commits, build, and Coding → Review → QA times (FR-15.5). */
@Component({
  selector: 'app-ticket-development',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Badge, DatePipe, Icon],
  styles: `
    .cycle { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 8px; }
    .cycle div { border: 1px solid var(--line); border-radius: var(--radius-field); padding: 6px 8px; }
    .item { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; min-height: 32px; }
    .item a { min-width: 0; overflow-wrap: anywhere; }
    code { font-size: 12px; color: var(--mut); }
    ul { list-style: none; margin: 0; padding: 0; }
  `,
  template: `
    <section aria-label="Development" class="stack">
      <div class="row-wrap"><h3 class="grow">Development</h3>
        @if (d()?.build; as b) { <app-badge [tone]="builds[b].tone">{{ builds[b].label }}</app-badge> }
      </div>
      @if (d(); as dev) {
        @if (empty()) {
          <div class="mut small">No branches or pull requests yet. Put {{ ticketKey() }} in a branch name, commit message or pull request title.</div>
        } @else {
          <div class="cycle" aria-label="Cycle time">
            <div><div class="mut small">Coding</div><b>{{ cycle().coding ?? '–' }}</b></div>
            <div><div class="mut small">Review</div><b>{{ cycle().review ?? '–' }}</b></div>
            <div><div class="mut small">QA</div><b>{{ cycle().qa ?? '–' }}</b></div>
          </div>
          <ul>
            @for (p of dev.pullRequests; track p.url) {
              <li class="item">
                <app-icon name="git" />
                <a [href]="p.url" target="_blank" rel="noopener">#{{ p.number }} {{ p.title }}</a>
                <app-badge [tone]="p.state === 'merged' ? 'ok' : p.state === 'open' ? 'pri' : 'late'">{{ p.draft && p.state === 'open' ? 'Draft' : stateLabel[p.state] }}</app-badge>
                @if (p.review === 'approved') { <app-badge tone="ok">Approved</app-badge> }
                @if (p.review === 'changes_requested') { <app-badge tone="watch">Changes requested</app-badge> }
                @if (p.build; as b) { <app-badge [tone]="builds[b].tone">{{ builds[b].label }}</app-badge> }
                <span class="mut small">{{ p.author }}</span>
              </li>
            }
            @for (b of dev.branches; track b.url) {
              <li class="item">
                <app-icon name="git" />
                <a [href]="b.url" target="_blank" rel="noopener">{{ b.name }}</a>
                @if (b.deleted) { <span class="mut small">deleted</span> }
              </li>
            }
          </ul>
          @if (dev.commits.length) {
            <ul aria-label="Last commits">
              @for (c of dev.commits; track c.url) {
                <li class="item">
                  <a [href]="c.url" target="_blank" rel="noopener"><code>{{ c.sha }}</code></a>
                  <span class="grow" style="min-width:0;overflow-wrap:anywhere">{{ c.message }}</span>
                  <span class="mut small">{{ c.author }} · {{ c.at | date: 'd MMM' }}</span>
                </li>
              }
            </ul>
          }
        }
      }
    </section>
  `,
})
export class TicketDevelopment {
  /** The ticket. */
  readonly ticketId = input.required<string>();
  /** Its key, for the hint. */
  readonly ticketKey = input('');

  private readonly api = inject(GitApi);
  protected readonly d = signal<Development | null>(null);
  protected readonly builds = BUILD;
  protected readonly stateLabel = { open: 'Open', closed: 'Closed', merged: 'Merged' };
  protected readonly empty = computed(() => {
    const d = this.d();
    return !d || (!d.branches.length && !d.pullRequests.length && !d.commits.length);
  });
  protected readonly cycle = computed(() => {
    const c = this.d()?.cycle;
    return {
      coding: span(c?.firstCommitAt ?? null, c?.prOpenedAt ?? null),
      review: span(c?.prOpenedAt ?? null, c?.prMergedAt ?? null),
      qa: span(c?.prMergedAt ?? null, c?.verifiedAt ?? null),
    };
  });

  constructor() {
    effect(() => {
      const id = this.ticketId();
      this.api.development(id).then((d) => this.d.set(d), () => this.d.set(null));
    });
  }
}
