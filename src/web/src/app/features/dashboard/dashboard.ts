import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { Params, RouterLink } from '@angular/router';
import { NotificationsService } from '../../core/notifications/notifications.service';
import { problem } from '../../core/api/api';
import { Dashboard as Data, DashboardApi, DashboardScope, Health, ProjectSummary, WorkItem, localToday } from '../../core/api/work';
import { describeActivity } from '../../shared/feed';
import { Avatar, Badge } from '../../shared/ui/avatar-badge';
import { Button } from '../../shared/ui/button';
import { Card } from '../../shared/ui/card';
import { Icon } from '../../shared/ui/icon';
import { Overlays } from '../../shared/ui/overlays';
import { Toasts } from '../../shared/ui/toast';
import { Burndown } from '../backlog/burndown';
import { ActiveSprint, SprintsApi } from '../backlog/sprints.api';
import { GettingStarted } from '../onboarding/getting-started';
import { PeopleApi, Team } from '../people/people.api';
import { TicketPanel } from '../tickets/ticket-panel';
import { TicketsApi } from '../tickets/tickets.api';
import { LoadTable } from '../workload/load-table';
import { Workload, WorkloadApi } from '../workload/workload.api';
import { Burnup } from './burnup';
import { Customize } from './customize';
import { CycleTrendChart, LeadTimes } from './cycle-trend';
import { HealthCard, bandColor } from './health-card';
import { CycleTrend, InsightsApi, Metric, UpcomingMilestone, clean } from './insights.api';
import { WidgetPlace, layoutOf } from './widgets';

/** One day in milliseconds. */
const DAY = 86_400_000;
/** Dashboard scope tabs (canvas order). My team and My reports show only to people with reports (FR-8.2). */
const SCOPES: { id: DashboardScope; label: string; managers?: true }[] = [
  { id: 'Portfolio', label: 'Portfolio' },
  { id: 'Mine', label: 'My work' },
  { id: 'Team', label: 'My team', managers: true },
  { id: 'Project', label: 'Project' },
  { id: 'Reports', label: 'My reports', managers: true },
];

/** Milestone risk → badge. */
const RISK = {
  NoDate: { tone: undefined, label: 'No date' },
  OnTrack: { tone: 'ok', label: 'On track' },
  AtRisk: { tone: 'risk', label: 'At risk' },
  Late: { tone: 'late', label: 'Late' },
} as const;

/** Canvas DesignDashLight / DesignDashDark (FR-8, beta widgets from real data). */
@Component({
  selector: 'app-dashboard',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Avatar, Badge, Button, Card, Customize, CycleTrendChart, DatePipe, GettingStarted, Icon, LeadTimes, RouterLink, Burndown, Burnup, HealthCard, LoadTable],
  styles: `
    .bar { display: flex; align-items: center; gap: 12px; flex-wrap: wrap; }
    .kpis { display: grid; grid-template-columns: repeat(5, minmax(0, 1fr)); gap: 12px; }
    .kpi { gap: 2px; padding: 14px 16px; }
    .kpi b { font-size: 28px; letter-spacing: -0.02em; }
    .projects { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 12px; }
    .pc { display: flex; flex-direction: column; gap: 10px; padding: 14px; border-radius: 14px; background: var(--pri-soft); }
    .grid { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 16px; align-items: start; }
    .w2 { grid-column: span 2; } .w3 { grid-column: 1 / -1; }
    .hb { font-weight: 600; }
    .split { display: flex; height: 8px; border-radius: 4px; overflow: hidden; gap: 2px; background: var(--track); }
    .meter { flex-grow: 1; height: 8px; border-radius: 4px; background: var(--track); }
    .meter > * { display: block; height: 8px; border-radius: 4px; background: var(--pri); }
    .srow { display: flex; align-items: center; gap: 10px; }
    .srow > span:first-child { width: 110px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .srow > b { width: 28px; text-align: right; }
    .list { display: flex; flex-direction: column; margin: 0 -10px; }
    .row { all: unset; box-sizing: border-box; display: flex; align-items: center; gap: 10px; padding: 8px 10px; border-radius: 12px; cursor: pointer; }
    .row:hover { background: var(--pri-soft); }
    .row:focus-visible { outline: 2px solid var(--pri); outline-offset: -2px; }
    .key { font-weight: 600; color: var(--link); width: 64px; flex-shrink: 0; }
    .ellip { flex-grow: 1; min-width: 0; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    h2 { margin: 0; font-size: 14px; font-weight: 600; flex-grow: 1; }
    .whead { display: flex; align-items: center; gap: 6px; }
    .ms { display: flex; flex-direction: column; gap: 4px; color: inherit; text-decoration: none; padding: 6px 10px; margin: 0 -10px; border-radius: 12px; }
    .ms:hover { background: var(--pri-soft); }
    .ms .meter { flex-grow: 0; }
    .num a { color: inherit; text-decoration: none; }
    .num a::after { content: ''; position: absolute; inset: 0; border-radius: inherit; }
    .kpi:has(a:focus-visible) { outline: 2px solid var(--pri); } .num a:focus-visible { outline: none; }
    select { height: 36px; max-width: min(260px, 100%); text-overflow: ellipsis; }
    @media (max-width: 1100px) { .kpis { grid-template-columns: repeat(3, minmax(0, 1fr)); } .grid, .projects { grid-template-columns: repeat(2, minmax(0, 1fr)); } }
    @media (max-width: 640px) { .kpis { grid-template-columns: repeat(2, minmax(0, 1fr)); } .grid, .projects { grid-template-columns: minmax(0, 1fr); } .w2, .w3 { grid-column: auto; } .desk { display: none; } }
  `,
  template: `
    @if (customizing()) {
      <app-customize [scope]="scope()" [layout]="layout()" [busy]="savingLayout()" (save)="saveLayout($event)" (closed)="customizing.set(false)" />
    } @else {
    <div class="page-head">
      <div class="grow">
        <div class="mut small"><span class="dot" style="background:var(--ok);display:inline-block"></span> Live</div>
        <h1>Super Dashboard</h1>
      </div>
      <a appButton routerLink="/app/dashboard/deep-dive" [queryParams]="link('Cycle')">Deep dive</a>
      <button appButton type="button" class="desk" [disabled]="!data()" (click)="customizing.set(true)"><app-icon name="sliders" [size]="16" />Customize</button>
    </div>
    <app-getting-started />
    <div class="bar" style="margin-bottom:16px">
      <div class="seg glass" role="tablist" aria-label="Scope">
        @for (s of scopes; track s.id) {
          @if (!s.managers || hasReports()) {
            <button type="button" role="tab" [attr.aria-selected]="scope() === s.id" (click)="setScope(s.id)">{{ s.label }}</button>
          }
        }
      </div>
      @if (scope() === 'Project') {
        <select class="btn" aria-label="Project" [value]="projectId()" (change)="pick($any($event.target).value)">
          @for (p of projectList(); track p.id) {
            <option [value]="p.id" [selected]="p.id === projectId()">{{ p.name }}</option>
          }
        </select>
      }
      @if (teams().length && scope() !== 'Mine') {
        <select class="btn" aria-label="Team" (change)="setTeam($any($event.target).value)">
          <option value="">All teams</option>
          @for (t of teams(); track t.id) {
            <option [value]="t.id">{{ t.name }}</option>
          }
        </select>
      }
    </div>

    @if (error()) {
      <div class="alert" role="alert">{{ error() }}</div>
    } @else if (data(); as d) {
      <div class="stack" style="gap:16px">
        <div class="kpis">
          <app-card class="kpi"><span class="mut small">Open tickets</span><b class="num"><a routerLink="/app/dashboard/deep-dive" [queryParams]="link('Open', true)" [attr.aria-label]="d.open + ' open tickets, open the list'">{{ d.open }}</a></b><span class="mut small">{{ d.scope === 'Project' ? projectName() : d.scope === 'Team' || d.scope === 'Reports' ? d.people + (d.people === 1 ? ' person' : ' people') : 'across ' + d.projects + (d.projects === 1 ? ' project' : ' projects') }}</span></app-card>
          <app-card class="kpi" [tint]="d.blocked ? 'block' : undefined"><span class="mut small">Blocked</span><b class="num" [style.color]="d.blocked ? 'var(--block)' : null"><a routerLink="/app/dashboard/deep-dive" [queryParams]="link('Blocked', true)" [attr.aria-label]="d.blocked + ' blocked tickets, open the list'">{{ d.blocked }}</a></b><span class="mut small">{{ d.blocked ? 'oldest ' + days(d.oldestBlockedDays) : 'nothing blocked' }}</span></app-card>
          <app-card class="kpi" [tint]="d.overdue ? 'late' : undefined"><span class="mut small">Overdue</span><b class="num" [style.color]="d.overdue ? 'var(--late)' : null"><a routerLink="/app/dashboard/deep-dive" [queryParams]="link('Overdue', true)" [attr.aria-label]="d.overdue + ' overdue tickets, open the list'">{{ d.overdue }}</a></b><span class="mut small">past the due date</span></app-card>
          <app-card class="kpi"><span class="mut small">Due this week</span><b class="num"><a routerLink="/app/dashboard/deep-dive" [queryParams]="link('DueSoon', true)" [attr.aria-label]="d.dueThisWeek + ' tickets due this week, open the list'">{{ d.dueThisWeek }}</a></b><span class="mut small">{{ d.unassignedDueThisWeek }} unassigned</span></app-card>
          <app-card class="kpi"><span class="mut small">Done this week</span><b class="num"><a routerLink="/app/dashboard/deep-dive" [queryParams]="link('Done', true)" [attr.aria-label]="d.doneThisWeek + ' tickets done this week, open the list'">{{ d.doneThisWeek }}</a></b><span class="mut small">last 7 days</span></app-card>
        </div>

        <div class="grid">
          @for (w of layout(); track w.id) {
            @switch (w.id) {
              @case ('projects') {
                <app-card [class]="'w' + w.width" [clear]="true">
            <div class="whead"><h2>Projects</h2></div>
            <div class="projects">
              @for (p of d.projectRows; track p.id) {
                <a class="pc" [routerLink]="['/app/projects', p.id]" style="color:inherit;text-decoration:none">
                  <div class="bar"><b class="grow">{{ p.name }}</b>
                    @if (p.health !== null) {
                      <span class="small hb num" [style.color]="band(p.healthBand)" [attr.aria-label]="'Health ' + p.health + ', ' + p.healthBand">{{ p.health }} · {{ p.healthBand }}</span>
                    } @else {
                      <span class="mut small">{{ p.key }}</span>
                    }
                  </div>
                  <div class="split" role="img" [attr.aria-label]="'Done ' + p.done + ', in flight ' + p.inFlight + ', to do ' + p.toDo">
                    <div [style.flex]="p.done" style="background:var(--pri)"></div>
                    <div [style.flex]="p.inFlight" style="background:var(--sand)"></div>
                    <div [style.flex]="p.toDo" style="background:var(--track)"></div>
                  </div>
                  <div class="mut small num">Done {{ p.done }} · In flight {{ p.inFlight }} · To do {{ p.toDo }}</div>
                  <div class="small">{{ projectNote(p) }}</div>
                </a>
              } @empty {
                <div class="mut small">No projects yet.</div>
              }
            </div>
          </app-card>
              }
              @case ('health') {
                @if (health(); as h) {
                <app-health-card [class]="'w' + w.width" [projectId]="projectId()" [health]="h" />
              } @else {
                <app-card [class]="'w' + w.width" [clear]="true"><div class="mut small">Loading health…</div></app-card>
              }
              }
              @case ('sprint') {
                <app-card [class]="'w' + w.width">
              <div class="whead"><h2 class="grow">Sprint progress</h2><a class="small" [routerLink]="['/app/projects', projectId(), 'backlog']">Backlog</a></div>
              @if (sprint(); as sp) {
                <div class="small" style="margin:4px 0 8px">
                  <b>{{ sp.name }}</b> · {{ sp.done }} of {{ sp.committed }} {{ sp.unit }} done · {{ sp.remaining }} remaining · {{ sp.workingDaysLeft }} working day{{ sp.workingDaysLeft === 1 ? '' : 's' }} left@if (sp.blocked) { · {{ sp.blocked }} blocked}
                </div>
                <app-burndown [data]="sp" />
              } @else {
                <div class="mut small">No sprint is running in this project.</div>
              }
            </app-card>
              }
              @case ('burnup') {
                @if (sprint(); as sp) {
<app-card [class]="'w' + w.width">
              <div class="whead"><h2>Sprint burn-up</h2><span class="mut small">{{ sp.name }}: scope and done</span></div>
              <app-burnup [data]="sp" />
            </app-card>
}
              }
              @case ('capacity') {
                @if (load4(); as l) {
@if (l.people.length) {
<app-card [class]="'w' + w.width">
              <div class="whead"><h2>Capacity, next 4 weeks</h2><a class="small" routerLink="/app/workload">Open workload</a></div>
              <app-load-table [data]="l" />
            </app-card>
}
}
              }
              @case ('cycle-trend') {
                <app-card [class]="'w' + w.width">
                <div class="whead"><h2>Cycle time trend</h2><a class="small" routerLink="/app/dashboard/deep-dive" [queryParams]="link('Cycle')">Deep dive</a></div>
                @if (trend(); as t) { <app-cycle-trend [data]="t" [filter]="filter()" (open)="openKey($event)" /> } @else { <div class="mut small">Loading…</div> }
              </app-card>
              }
              @case ('lead-times') {
                <app-card [class]="'w' + w.width">
                <div class="whead"><h2>Lead time distribution</h2><a class="small" routerLink="/app/dashboard/deep-dive" [queryParams]="link('Lead')">Deep dive</a></div>
                @if (trend(); as t) { <app-lead-times [data]="t" [filter]="filter()" /> } @else { <div class="mut small">Loading…</div> }
              </app-card>
              }
              @case ('milestones') {
                <app-card [class]="'w' + w.width">
                <div class="whead"><h2>Upcoming milestones</h2></div>
                @for (m of milestones(); track m.id) {
                  <a class="ms" [routerLink]="['/app/projects', m.projectId, 'milestones', m.id]">
                    <span class="whead"><b class="ellip">{{ m.name }}</b><app-badge [tone]="risk[m.risk].tone">{{ risk[m.risk].label }}</app-badge></span>
                    <span class="meter" role="img" [attr.aria-label]="m.done + ' of ' + m.total + ' tickets done'"><span [style.width.%]="m.total ? (m.done / m.total) * 100 : 0"></span></span>
                    <span class="mut small">{{ m.projectName }} · {{ m.done }} of {{ m.total }} done{{ m.targetDate ? ' · ' : '' }}{{ m.targetDate | date: 'd MMM' }}</span>
                    @if (m.why) { <span class="small">{{ m.why }}</span> }
                  </a>
                } @empty {
                  <div class="mut small">{{ milestones() ? 'No open milestones.' : 'Loading…' }}</div>
                }
              </app-card>
              }
              @case ('status') {
                <app-card [class]="'w' + w.width">
            <div class="whead"><h2>Status breakdown</h2></div>
            @for (s of d.statuses; track s.name) {
              <div class="srow">
                <span>{{ s.name }}</span>
                <div class="meter"><div [style.width.%]="(s.count / maxStatus()) * 100" [style.background]="s.category === 'Done' ? 'var(--sand)' : null"></div></div>
                <b class="num">{{ s.count }}</b>
              </div>
            } @empty {
              <div class="mut small">No tickets yet.</div>
            }
            <div class="mut small">Statuses with the same name add up across projects</div>
          </app-card>
              }
              @case ('blockers') {
                <app-card [class]="'w' + w.width" [tint]="d.blockedList.length ? 'block' : undefined">
            <div class="whead"><h2>Blockers, oldest first</h2></div>
            <div class="list">
              @for (t of d.blockedList; track t.id) {
                <button type="button" class="row" (click)="open(t)">
                  <span class="key num">{{ t.key }}</span><span class="ellip">{{ t.blockedReason }}</span>
                  <span class="badge num" [style.color]="blockedDays(t) >= 2 ? 'var(--block)' : 'var(--risk)'" [style.background]="'color-mix(in srgb, ' + (blockedDays(t) >= 2 ? 'var(--block)' : 'var(--risk)') + ' 12%, transparent)'">{{ days(blockedDays(t)) }}</span>
                </button>
              } @empty {
                <div class="mut small" style="padding:0 10px">Nothing blocked.</div>
              }
            </div>
          </app-card>
              }
              @case ('blocker-ages') {
                <app-card [class]="'w' + w.width" [tint]="d.blocked ? 'block' : undefined">
            <div class="whead"><h2>Blockers by age</h2></div>
            @for (a of d.blockedAges; track a.label) {
              <div class="srow">
                <span>{{ a.label }}</span>
                <div class="meter"><div [style.width.%]="(a.count / maxAge()) * 100" [style.background]="$index >= 2 ? 'var(--block)' : 'var(--risk)'"></div></div>
                <b class="num">{{ a.count }}</b>
              </div>
            }
            <div class="mut small">Open blocked tickets by how long they have waited</div>
          </app-card>
              }
              @case ('due') {
                <app-card [class]="'w' + w.width" [tint]="d.overdue ? 'late' : undefined">
            <div class="whead"><h2>Overdue and due soon</h2></div>
            <div class="list">
              @for (t of d.dueList; track t.id) {
                <button type="button" class="row" (click)="open(t)">
                  <span class="key num">{{ t.key }}</span><span class="ellip">{{ t.title }}</span>
                  <span class="badge num" [style.color]="late(t) ? 'var(--late)' : 'var(--risk)'" [style.background]="'color-mix(in srgb, ' + (late(t) ? 'var(--late)' : 'var(--risk)') + ' 12%, transparent)'">{{ dueText(t) }}</span>
                </button>
              } @empty {
                <div class="mut small" style="padding:0 10px">Nothing due this week.</div>
              }
            </div>
            <div class="mut small">Every row opens the ticket in the side panel</div>
          </app-card>
              }
              @case ('workload') {
                <app-card [class]="'w' + w.width">
            <div class="whead"><h2>Workload</h2></div>
            @for (w of d.workload; track w.userId) {
              <div class="srow">
                <span>{{ w.name }}</span>
                <div class="meter"><div [style.width.%]="(w.open / maxLoad()) * 100"></div></div>
                <b class="num">{{ w.open }}</b>
              </div>
              <div class="mut small" style="margin:-8px 0 0 120px">{{ w.sprintPoints }} pts · {{ w.sprintHours }} h in active sprints{{ w.blocked ? ' · ' + w.blocked + ' blocked' : '' }}{{ w.overdue ? ' · ' + w.overdue + ' overdue' : '' }}</div>
            } @empty {
              <div class="mut small">{{ d.scope === 'Team' || d.scope === 'Reports' ? 'Nobody reports to you yet.' : 'No open tickets.' }}</div>
            }
            <div class="mut small">Open tickets per person; points and hours still open in active sprints.</div>
          </app-card>
              }
              @case ('activity') {
                <app-card [class]="'w' + w.width">
            <div class="whead"><h2>Recent activity</h2></div>
            @for (a of d.activity; track $index) {
              <div class="bar" style="flex-wrap:nowrap">
                <app-avatar [name]="a.actorName" [size]="28" aria-hidden="true" />
                <span class="ellip" style="white-space:normal"><b>{{ a.actorName }}</b>&nbsp;<span class="mut">{{ describe(a) }}</span></span>
                <span class="mut small num" style="white-space:nowrap">{{ ago(a.at) }}</span>
              </div>
            } @empty {
              <div class="mut small">No activity yet.</div>
            }
          </app-card>
              }
            }
          }
        </div>
      </div>
    } @else {
      <div class="mut">Loading…</div>
    }
    }
  `,
})
export class Dashboard {
  /** Dashboard API client. */
  private readonly api = inject(DashboardApi);
  /** Sprints API client (Project scope sprint widget). */
  private readonly sprints = inject(SprintsApi);
  /** Workload API client. */
  private readonly workload = inject(WorkloadApi);
  /** Insights API client. */
  private readonly insights = inject(InsightsApi);
  /** Shows toast messages. */
  private readonly toasts = inject(Toasts);
  /** Cycle-time trend and lead times; null while loading. */
  protected readonly trend = signal<CycleTrend | null>(null);
  /** Next milestones; null while loading. */
  protected readonly milestones = signal<UpcomingMilestone[] | null>(null);
  /** Risk badges, for the template. */
  protected readonly risk = RISK;
  /** Saved layouts read so far, per scope; null = the default. */
  private readonly saved = signal<Partial<Record<DashboardScope, WidgetPlace[] | null>>>({});
  /** Widgets of the current scope in the user's order. */
  protected readonly layout = computed(() => layoutOf(this.scope(), this.saved()[this.scope()]));
  /** Customize mode. */
  protected readonly customizing = signal(false);
  protected readonly savingLayout = signal(false);
  /** Activity text, for the template. */
  protected readonly describe = describeActivity;
  /** Active teams for the filter. */
  protected readonly teams = signal<Team[]>([]);
  /** Picked team id; '' = everyone. */
  private readonly teamId = signal('');
  /** The dashboard's filter as Deep dive query params. */
  protected readonly filter = computed<Params>(() =>
    clean({ scope: this.scope(), projectId: this.scope() === 'Project' ? this.projectId() : '', teamId: this.scope() === 'Mine' ? '' : this.teamId() }),
  );
  /** Load of the next four weeks; null while loading. */
  protected readonly load4 = signal<Workload | null>(null);
  /** Active sprint of the picked project (Project scope); null when none. */
  protected readonly sprint = signal<ActiveSprint | null>(null);
  /** Health of the picked project (Project scope); null while loading. */
  protected readonly health = signal<Health | null>(null);
  /** True when someone reports to the user (shows My team / My reports). */
  protected readonly hasReports = signal(false);
  /** Band → token colour, for the template. */
  protected readonly band = bandColor;
  /** Opens dialogs and side panels. */
  private readonly overlays = inject(Overlays);
  /** Scope tabs, for the template. */
  protected readonly scopes = SCOPES;
  /** Selected scope. */
  protected readonly scope = signal<DashboardScope>('Portfolio');
  /** Project picked for the Project scope. */
  protected readonly projectId = signal<string>('');
  /** Projects for the picker (from the portfolio rows). */
  protected readonly projectList = signal<ProjectSummary[]>([]);
  /** Loaded dashboard; null while loading. */
  protected readonly data = signal<Data | null>(null);
  /** Error text to show; null when none. */
  protected readonly error = signal<string | null>(null);
  /** Largest status count (scales the status bars). */
  protected readonly maxStatus = computed(() => Math.max(1, ...(this.data()?.statuses.map((s) => s.count) ?? [])));
  /** Largest open count per person (scales the workload bars). */
  protected readonly maxLoad = computed(() => Math.max(1, ...(this.data()?.workload.map((w) => w.open) ?? [])));
  /** Largest blocker-age bucket. */
  protected readonly maxAge = computed(() => Math.max(1, ...(this.data()?.blockedAges.map((a) => a.count) ?? [])));
  /** Name of the picked project. */
  protected readonly projectName = computed(() => this.projectList().find((p) => p.id === this.projectId())?.name ?? '');

  /** Loads now, and again on every live notification and new ticket. */
  constructor() {
    // Live: a notification ping (block, assignment, mention) refreshes the numbers. The effect's first run is the initial load.
    const notes = inject(NotificationsService);
    const tickets = inject(TicketsApi);
    inject(PeopleApi).teams().then((t) => this.teams.set(t.filter((x) => !x.archived)), () => undefined);
    effect(() => {
      notes.pings();
      tickets.created();
      untracked(() => void this.load());
    });
  }

  /**
   * Switches Portfolio / My work / Project and reloads.
   * @param s The scope.
   */
  protected setScope(s: DashboardScope): void {
    this.scope.set(s);
    if (s === 'Project' && !this.projectId()) this.projectId.set(this.projectList()[0]?.id ?? '');
    void this.load();
  }

  /**
   * Picks the project for the Project scope.
   * @param id The project id.
   */
  protected pick(id: string): void {
    this.projectId.set(id);
    void this.load();
  }

  /**
   * Shows one team's numbers.
   * @param id The team, or '' for everyone.
   */
  protected setTeam(id: string): void {
    this.teamId.set(id);
    void this.load();
  }

  /** Loads the dashboard for the current scope. */
  private async load(): Promise<void> {
    if (this.scope() === 'Project' && !this.projectId()) {
      this.data.set(null);
      this.error.set('No projects to show yet.');
      return;
    }
    try {
      const project = this.scope() === 'Project' ? this.projectId() : undefined;
      const team = this.scope() === 'Mine' ? undefined : this.teamId() || undefined;
      const scope = this.scope();
      const [d, saved, sprint, health, load] = await Promise.all([
        this.api.get(scope, project, team),
        scope in this.saved() ? this.saved()[scope] : this.insights.layout(scope).catch(() => null),
        project ? this.sprints.active(project).catch(() => null) : null,
        project ? this.api.health(project).catch(() => null) : null,
        this.scope() === 'Mine' ? null : this.workload.weeks({ weeks: 4, projectId: project, teamId: team }).catch(() => null),
      ]);
      this.saved.update((s) => ({ ...s, [scope]: saved }));
      this.sprint.set(sprint);
      this.health.set(health);
      this.load4.set(load);
      this.hasReports.set(d.hasReports);
      if (d.scope === 'Portfolio') this.projectList.set(d.projectRows);
      this.error.set(null);
      this.data.set(d);
      void this.loadInsights();
    } catch (e) {
      this.error.set(problem(e).title);
    }
  }

  /** Loads the heavier widgets after the page is up, and only those on it. */
  private async loadInsights(): Promise<void> {
    const [filter, shown] = [this.filter(), this.layout().map((w) => w.id)];
    const [trend, milestones] = await Promise.all([
      shown.some((id) => id === 'cycle-trend' || id === 'lead-times') ? this.insights.cycle(filter).catch(() => null) : null,
      shown.includes('milestones') ? this.insights.milestones(filter).catch(() => []) : null,
    ]);
    if (filter !== this.filter()) return;
    this.trend.set(trend);
    this.milestones.set(milestones);
  }

  /**
   * Deep dive link that keeps the dashboard's filter.
   * @param metric The metric.
   * @param list Open the ticket list too ("Done this week" = the last 7 days).
   */
  protected link(metric: Metric, list = false): Params {
    const week = new Date(Date.parse(localToday()) - 6 * DAY).toISOString().slice(0, 10);
    return { ...this.filter(), metric, ...(list ? { list: 1 } : {}), ...(metric === 'Done' ? { from: week } : {}) };
  }

  /**
   * Saves the layout of this scope for this user.
   * @param widgets The layout; null = the default.
   */
  protected async saveLayout(widgets: WidgetPlace[] | null): Promise<void> {
    this.savingLayout.set(true);
    try {
      await this.insights.saveLayout(this.scope(), widgets);
      this.saved.update((s) => ({ ...s, [this.scope()]: widgets }));
      this.customizing.set(false);
      this.toasts.show(widgets ? 'Layout saved' : 'Default layout is back');
      void this.loadInsights();
    } catch (e) {
      this.toasts.show(problem(e).title);
    } finally {
      this.savingLayout.set(false);
    }
  }

  /**
   * Opens the ticket side panel; reloads when it closes.
   * @param t The ticket.
   */
  protected open(t: WorkItem): void {
    this.openKey(t.key);
  }

  /**
   * The same by ticket key.
   * @param key Ticket key.
   */
  protected openKey(key: string): void {
    this.overlays.openSidePanel(TicketPanel, { key }, `Ticket ${key}`).closed.subscribe(() => void this.load());
  }

  /**
   * 0 → "today", 1 → "1 day", n → "n days".
   * @param n Number of days.
   */
  protected days(n: number): string {
    return n === 0 ? 'today' : n === 1 ? '1 day' : `${n} days`;
  }

  /**
   * Whole days since the ticket was blocked.
   * @param t The ticket.
   */
  protected blockedDays(t: WorkItem): number {
    return Math.max(0, Math.floor((Date.now() - Date.parse(t.blockedAt ?? '')) / DAY) || 0);
  }

  /**
   * True when the due date has passed.
   * @param t The ticket.
   */
  protected late(t: WorkItem): boolean {
    return !!t.dueDate && t.dueDate < localToday();
  }

  /**
   * "2 days late", "Today", "Tomorrow" or "In n days".
   * @param t The ticket.
   */
  protected dueText(t: WorkItem): string {
    const diff = Math.round((Date.parse(t.dueDate ?? '') - Date.parse(localToday())) / DAY);
    return diff < 0 ? `${-diff} ${diff === -1 ? 'day' : 'days'} late` : diff === 0 ? 'Today' : diff === 1 ? 'Tomorrow' : `In ${diff} days`;
  }

  /**
   * Blocked/overdue summary for a project row.
   * @param p The project row.
   */
  protected projectNote(p: ProjectSummary): string {
    const parts = [p.blocked && `${p.blocked} blocked`, p.overdue && `${p.overdue} overdue`].filter(Boolean);
    return parts.length ? parts.join(' · ') : 'Nothing blocked or overdue';
  }

  /**
   * Short age: "now", "5 min", "3 h", "2 d".
   * @param at ISO time.
   */
  protected ago(at: string): string {
    const m = Math.floor((Date.now() - Date.parse(at)) / 60_000);
    return m < 1 ? 'now' : m < 60 ? `${m} min` : m < 1440 ? `${Math.floor(m / 60)} h` : `${Math.floor(m / 1440)} d`;
  }
}
