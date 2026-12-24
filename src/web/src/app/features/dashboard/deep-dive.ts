import { DatePipe, TitleCasePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { problem } from '../../core/api/api';
import { DashboardApi, DashboardScope, Health, localToday } from '../../core/api/work';
import { Button, Field } from '../../shared/ui/button';
import { Card } from '../../shared/ui/card';
import { Icon } from '../../shared/ui/icon';
import { Overlays } from '../../shared/ui/overlays';
import { PeopleApi, Team } from '../people/people.api';
import { ProjectRow, ProjectsApi } from '../projects/projects.api';
import { TicketPanel } from '../tickets/ticket-panel';
import { FlowChart } from './flow-chart';
import { HealthCard } from './health-card';
import { FlowView, GROUPS, Group, InsightFilter, InsightRow, InsightTicket, InsightsApi, METRICS, Metric, clean } from './insights.api';

const SCOPE_LABEL: Record<DashboardScope, string> = { Portfolio: 'All projects', Mine: 'My work', Team: 'My team', Project: 'Project', Reports: 'My reports' };

/** Deep dive (canvas DashboardDeepDive, FR-8.1, 8.4, 7.1): one metric per group, and the tickets behind every number. The URL holds the whole view. */
@Component({
  selector: 'app-deep-dive',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Button, Card, DatePipe, Field, FlowChart, HealthCard, Icon, RouterLink, TitleCasePipe],
  styles: `
    .filters { display: flex; flex-wrap: wrap; gap: 12px; align-items: end; padding: 14px 16px; }
    .filters label { display: flex; flex-direction: column; gap: 4px; font-size: 12px; color: var(--mut); min-width: 0; }
    .two { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 16px; align-items: start; }
    h2 { margin: 0; font-size: 15px; font-weight: 600; }
    .link { all: unset; cursor: pointer; color: var(--link); font-weight: 600; min-height: 28px; display: inline-flex; align-items: center; }
    .link:hover { text-decoration: underline; } .link:focus-visible { outline: 2px solid var(--pri); outline-offset: 2px; border-radius: 4px; }
    tr.on td { background: var(--pri-soft); }
    tfoot td { font-weight: 600; }
    .srow { display: grid; grid-template-columns: 120px minmax(0, 1fr) 64px; align-items: center; gap: 10px; }
    .srow > :first-child { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .meter { height: 8px; border-radius: 4px; background: var(--track); }
    .meter div { height: 8px; border-radius: 4px; background: var(--chart-1); }
    .r { text-align: right; }
    @media (max-width: 900px) { .two { grid-template-columns: minmax(0, 1fr); } }
    @media (max-width: 640px) { .filters label { flex: 1 1 calc(50% - 6px); } .r { text-align: left; } }
  `,
  template: `
    <div class="mut small"><a routerLink="/app/dashboard">Dashboard</a> / {{ crumb() }}</div>
    <div class="page-head">
      <h1 class="grow">Super Dashboard · Deep dive</h1>
      <a appButton routerLink="/app/dashboard">Back to overview</a>
    </div>
    <div class="stack" style="gap:16px">
      <section class="box filters" aria-label="Filters">
        <label>Metric
          <select appField [value]="metric()" (change)="set({ metric: $any($event.target).value })">
            @for (m of metrics; track m.id) { <option [value]="m.id" [selected]="m.id === metric()">{{ m.label }}</option> }
          </select>
        </label>
        <label>Group by
          <select appField [value]="by()" (change)="set({ by: $any($event.target).value })">
            @for (g of groups; track g.id) { <option [value]="g.id" [selected]="g.id === by()">{{ g.label }}</option> }
          </select>
        </label>
        <label>Project
          <select appField (change)="pickProject($any($event.target).value)">
            <option value="">{{ filter().projectId ? 'All projects' : scopeLabel() }}</option>
            @for (p of projects(); track p.id) { <option [value]="p.id" [selected]="p.id === filter().projectId">{{ p.name }}</option> }
          </select>
        </label>
        @if (teams().length) {
          <label>Team
            <select appField (change)="set({ teamId: $any($event.target).value })">
              <option value="">All teams</option>
              @for (t of teams(); track t.id) { <option [value]="t.id" [selected]="t.id === filter().teamId">{{ t.name }}</option> }
            </select>
          </label>
        }
        @if (info().dated) {
          <label>Finished from <input appField type="date" [value]="from()" [max]="to()" (change)="set({ from: $any($event.target).value })" /></label>
          <label>to <input appField type="date" [value]="to()" [min]="from()" [max]="today" (change)="set({ to: $any($event.target).value })" /></label>
        }
        <a appButton [href]="csv()" download><app-icon name="download" [size]="16" />Export CSV</a>
      </section>

      @if (error()) {
        <div class="alert" role="alert">{{ error() }}</div>
      } @else {
        <section class="box" style="padding:16px" aria-label="Table">
          <div class="row-wrap" style="margin-bottom:8px"><h2>{{ info().label }} by {{ groupLabel() }}</h2><span class="mut small">{{ info().hint }}{{ info().days ? '. Calendar days' : '' }}</span></div>
          @if (table(); as t) {
            @if (t.rows.length) {
              <table class="table">
                <thead>
                  <tr><th scope="col">{{ groupLabel() | titlecase }}</th><th scope="col" class="r">Tickets</th><th scope="col" class="r">Points</th>@if (info().days) { <th scope="col" class="r">Median days</th><th scope="col" class="r">85% within</th> }</tr>
                </thead>
                <tbody>
                  @for (r of t.rows; track r.value) {
                    <tr [class.on]="listed() && value() === r.value">
                      <td><button type="button" class="link" [attr.aria-label]="r.label + ': show its ' + r.tickets + ' tickets'" (click)="show(r)">{{ r.label }}</button></td>
                      <td class="num r" data-label="Tickets">{{ r.tickets }}</td><td class="num r" data-label="Points">{{ r.points }}</td>
                      @if (info().days) { <td class="num r" data-label="Median days">{{ r.median }}</td><td class="num r" data-label="85% within">{{ r.p85 }} days</td> }
                    </tr>
                  }
                </tbody>
                <tfoot>
                  <tr>
                    <td><button type="button" class="link" (click)="show(null)">All tickets</button></td>
                    <td class="num r" data-label="Tickets">{{ t.total.tickets }}</td><td class="num r" data-label="Points">{{ t.total.points }}</td>
                    @if (info().days) { <td class="num r" data-label="Median days">{{ t.total.median }}</td><td class="num r" data-label="85% within">{{ t.total.p85 }} days</td> }
                  </tr>
                </tfoot>
              </table>
              @if (by() === 'Label' || by() === 'Team') { <div class="mut small" style="margin-top:8px">A ticket can be in more than one {{ by() === 'Label' ? 'label' : 'team' }}, so the rows can add up to more than all tickets.</div> }
            } @else {
              <div class="mut small">{{ info().dated ? 'No finished tickets with this metric in these dates.' : 'No tickets here right now.' }}</div>
            }
          } @else {
            <div class="mut small">Loading…</div>
          }
        </section>

        @if (listed()) {
          <section class="box" style="padding:16px" id="tickets" aria-label="Tickets">
            <div class="row-wrap" style="margin-bottom:8px"><h2 class="grow">{{ listTitle() }}</h2><button appButton="flat" type="button" (click)="set({ list: '' })">Close list</button></div>
            <table class="table">
              <thead><tr><th scope="col">Key</th><th scope="col">Title</th>@if (info().days || metric() === 'Blocked') { <th scope="col" class="r">{{ info().days ? info().label : 'Blocked for' }}</th> }@if (metric() === 'Blocked') { <th scope="col">Reason</th> }<th scope="col">Status</th><th scope="col">Assignee</th><th scope="col">{{ info().dated ? 'Done' : 'Due' }}</th></tr></thead>
              <tbody>
                @for (t of tickets().items; track t.id) {
                  <tr>
                    <td><button type="button" class="link num" (click)="open(t.key)">{{ t.key }}</button></td>
                    <td data-label="Title">{{ t.title }}</td>
                    @if (info().days || metric() === 'Blocked') { <td class="num r" [attr.data-label]="info().days ? info().label : 'Blocked for'">{{ t.days }} days</td> }
                    @if (metric() === 'Blocked') { <td data-label="Reason">{{ t.reason }}</td> }
                    <td data-label="Status">{{ t.status }}</td><td data-label="Assignee">{{ t.assignee }}</td>
                    <td class="num" [attr.data-label]="info().dated ? 'Done' : 'Due'">{{ (info().dated ? t.doneDay : t.dueDate) | date: 'd MMM' }}</td>
                  </tr>
                } @empty {
                  <tr><td colspan="7" class="mut">{{ loadingList() ? 'Loading…' : 'No tickets match.' }}</td></tr>
                }
              </tbody>
            </table>
            @if (tickets().items.length < tickets().total) {
              <button appButton type="button" style="margin-top:12px" [disabled]="loadingList()" (click)="more()">Show more ({{ tickets().total - tickets().items.length }} left)</button>
            }
          </section>
        }

        <div class="two">
          <app-card>
            <h2>Time in status (average)</h2>
            @if (flow(); as f) {
              @if (f.statuses.length) {
                <div class="mut small">Days per ticket, {{ f.tickets }} finished {{ f.tickets === 1 ? 'ticket' : 'tickets' }}, {{ from() | date: 'd MMM' }} to {{ to() | date: 'd MMM' }}. {{ slowest() }} is the slowest step.</div>
                @for (s of f.statuses; track s.status) {
                  <div class="srow"><span>{{ s.status }}</span><div class="meter"><div [style.width.%]="(s.days / maxDays()) * 100"></div></div><b class="num r">{{ s.days }} d</b></div>
                }
              } @else {
                <div class="mut small">No tickets finished in these dates.</div>
              }
            } @else { <div class="mut small">Loading…</div> }
          </app-card>
          <app-card>
            <h2>Cumulative flow</h2>
            @if (flow(); as f) { <app-flow-chart [days]="f.days" /> } @else { <div class="mut small">Loading…</div> }
          </app-card>
        </div>
        @if (health(); as h) { <app-health-card [projectId]="filter().projectId!" [health]="h" /> }
      }
    </div>
  `,
})
export class DeepDive {
  private readonly api = inject(InsightsApi);
  private readonly dashboard = inject(DashboardApi);
  private readonly router = inject(Router);
  private readonly overlays = inject(Overlays);
  private readonly query = toSignal(inject(ActivatedRoute).queryParamMap, { requireSync: true });
  protected readonly metrics = METRICS;
  protected readonly groups = GROUPS;
  protected readonly today = localToday();

  /** The metric from the URL. */
  protected readonly info = computed(() => METRICS.find((m) => m.id === this.query().get('metric')) ?? METRICS[0]);
  protected readonly metric = computed<Metric>(() => this.info().id);
  /** The grouping from the URL. */
  protected readonly by = computed<Group>(() => GROUPS.find((g) => g.id === this.query().get('by'))?.id ?? 'Project');
  protected readonly groupLabel = computed(() => GROUPS.find((g) => g.id === this.by())!.label.toLowerCase());
  protected readonly to = computed(() => this.query().get('to') || this.today);
  /** First day; 30 days when the URL has none. */
  protected readonly from = computed(() => this.query().get('from') || new Date(Date.parse(this.to()) - 29 * 86_400_000).toISOString().slice(0, 10));
  protected readonly filter = computed<InsightFilter>(() => {
    const q = this.query();
    return { scope: (q.get('scope') as DashboardScope) || undefined, projectId: q.get('projectId') || undefined, teamId: q.get('teamId') || undefined, from: this.from(), to: this.to() };
  });
  /** Picked group value; null = every ticket. */
  protected readonly value = computed(() => this.query().get('value'));
  /** The ticket list is open. */
  protected readonly listed = computed(() => !!this.query().get('list'));
  /** What the list asks for; a string, so it only reloads on a real change. */
  private readonly listQuery = computed(() => {
    const q = this.query();
    return this.listed() ? JSON.stringify(clean({ ...this.filter(), metric: this.metric(), by: q.get('value') ? this.by() : null, value: q.get('value'), over: q.get('over'), upTo: q.get('upTo') })) : '';
  });
  private readonly tableQuery = computed(() => JSON.stringify([this.metric(), this.by(), this.filter()]));
  private readonly flowQuery = computed(() => JSON.stringify(this.filter()));

  protected readonly table = signal<{ rows: InsightRow[]; total: InsightRow } | null>(null);
  protected readonly tickets = signal<{ total: number; items: InsightTicket[] }>({ total: 0, items: [] });
  protected readonly loadingList = signal(false);
  protected readonly flow = signal<FlowView | null>(null);
  protected readonly health = signal<Health | null>(null);
  protected readonly projects = signal<ProjectRow[]>([]);
  protected readonly teams = signal<Team[]>([]);
  protected readonly error = signal<string | null>(null);

  protected readonly csv = computed(() => this.api.csvUrl(this.metric(), this.by(), this.filter()));
  protected readonly maxDays = computed(() => Math.max(0.1, ...(this.flow()?.statuses.map((s) => s.days) ?? [])));
  protected readonly slowest = computed(() => this.flow()?.statuses.reduce((a, b) => (b.days > a.days ? b : a)).status);
  protected readonly scopeLabel = computed(() => SCOPE_LABEL[this.filter().scope ?? 'Portfolio'] ?? SCOPE_LABEL.Portfolio);
  protected readonly crumb = computed(() => {
    const p = this.projects().find((x) => x.id === this.filter().projectId);
    return p ? `Project: ${p.name}` : this.scopeLabel();
  });
  protected readonly listTitle = computed(() => {
    const [row, q] = [this.table()?.rows.find((r) => r.value === this.value()), this.query()];
    const days = q.get('over') ? (q.get('upTo') ? `, ${q.get('over')} to ${q.get('upTo')} days` : `, more than ${q.get('over')} days`) : '';
    return `${this.tickets().total} ${this.tickets().total === 1 ? 'ticket' : 'tickets'}: ${this.info().label}${row ? ', ' + row.label : ''}${days}`;
  });

  /** Loads each part when its own piece of the URL changes. */
  constructor() {
    inject(ProjectsApi).list().then((p) => this.projects.set(p), () => undefined);
    inject(PeopleApi).teams().then((t) => this.teams.set(t.filter((x) => !x.archived)), () => undefined);
    effect(() => {
      const key = this.tableQuery();
      untracked(() => void this.loadTable(key));
    });
    effect(() => {
      const key = this.flowQuery();
      untracked(() => void this.loadFlow(key));
    });
    effect(() => {
      const key = this.listQuery();
      untracked(() => {
        this.tickets.set({ total: 0, items: [] });
        if (key) void this.loadList(key, 0);
      });
    });
  }

  /**
   * Changes the view; a new metric, group or filter closes the old list.
   * @param change Query values; '' removes one.
   */
  protected set(change: Record<string, string>): void {
    void this.router.navigate([], { queryParams: { value: null, over: null, upTo: null, list: null, ...Object.fromEntries(Object.entries(change).map(([k, v]) => [k, v || null])) }, queryParamsHandling: 'merge' });
  }

  /**
   * Shows one project, or all of them again.
   * @param id The project, or ''.
   */
  protected pickProject(id: string): void {
    this.set({ projectId: id, scope: id ? 'Project' : 'Portfolio' });
  }

  /**
   * Opens the tickets behind a row.
   * @param row The row; null = the total.
   */
  protected show(row: InsightRow | null): void {
    this.set({ list: '1', value: row?.value ?? '' });
  }

  /** The next page of the list. */
  protected more(): void {
    void this.loadList(this.listQuery(), Math.ceil(this.tickets().items.length / 50));
  }

  /**
   * Opens the ticket side panel.
   * @param key Ticket key.
   */
  protected open(key: string): void {
    this.overlays.openSidePanel(TicketPanel, { key }, `Ticket ${key}`);
  }

  private async loadTable(key: string): Promise<void> {
    this.table.set(null);
    try {
      const t = await this.api.table(this.metric(), this.by(), this.filter());
      if (key === this.tableQuery()) {
        this.table.set(t);
        this.error.set(null);
      }
    } catch (e) {
      this.error.set(problem(e).status === 404 ? 'This project does not exist or you have no access to it.' : problem(e).title);
    }
  }

  private async loadFlow(key: string): Promise<void> {
    const project = this.filter().projectId;
    const [flow, health] = await Promise.all([this.api.flow(this.filter()).catch(() => null), project ? this.dashboard.health(project).catch(() => null) : null]);
    if (key === this.flowQuery()) {
      this.flow.set(flow);
      this.health.set(health);
    }
  }

  private async loadList(key: string, page: number): Promise<void> {
    this.loadingList.set(true);
    try {
      const next = await this.api.tickets(JSON.parse(key) as object, page);
      if (key === this.listQuery()) this.tickets.update((t) => ({ total: next.total, items: page ? [...t.items, ...next.items] : next.items }));
    } catch (e) {
      this.error.set(problem(e).title);
    } finally {
      this.loadingList.set(false);
    }
  }
}
