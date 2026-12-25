import { CdkDrag, CdkDragDrop, CdkDragHandle, CdkDropList, CdkDropListGroup } from '@angular/cdk/drag-drop';
import { CdkMenu, CdkMenuItem, CdkMenuTrigger } from '@angular/cdk/menu';
import { DatePipe, NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, computed, effect, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { problem } from '../../core/api/api';
import { Badge } from '../../shared/ui/avatar-badge';
import { Button } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { Overlays } from '../../shared/ui/overlays';
import { Toasts } from '../../shared/ui/toast';
import { LAST_PROJECT_KEY } from '../board/project-board';
import { ProjectsApi } from '../projects/projects.api';
import { TicketsApi } from '../tickets/tickets.api';
import { Burndown } from './burndown';
import { CompleteSprint, CompleteSprintData, EditSprint, EditSprintData } from './sprint-dialogs';
import { ActiveSprint, Backlog as BacklogData, BacklogTicket, PlannedSprint, SprintsApi, loadPercent, rankBetween } from './sprints.api';

/** Canvas Backlog / MobileBacklog: active sprint with burndown, planned sprints with capacity, ranked backlog (FR-5.2). */
@Component({
  selector: 'app-backlog',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CdkDropListGroup, CdkDropList, CdkDrag, CdkDragHandle, CdkMenu, CdkMenuItem, CdkMenuTrigger, DatePipe, NgTemplateOutlet, RouterLink, Badge, Button, Icon, Burndown],
  styles: `
    .layout { display: grid; grid-template-columns: minmax(0, 1fr) 280px; gap: 16px; align-items: start; }
    .sprint { padding: 16px; margin-bottom: 16px; }
    .shead { display: flex; flex-wrap: wrap; align-items: center; gap: 8px 12px; margin-bottom: 10px; }
    .shead h2 { font-size: 16px; margin: 0; }
    .meter { height: 6px; border-radius: 999px; background: var(--line); overflow: hidden; margin: 6px 0 10px; }
    .meter > span { display: block; height: 100%; border-radius: 999px; background: var(--chart-1); }
    .meter.over > span { background: var(--block); }
    .list { min-height: 44px; border-radius: 10px; display: grid; gap: 4px; }
    .list.empty { border: 1px dashed var(--line); place-items: center; color: var(--mut); font-size: 13px; }
    .row { display: grid; grid-template-columns: 20px 64px minmax(0, 1fr) auto 32px; gap: 8px; align-items: center; min-height: 40px;
      padding: 4px 6px; border-radius: 10px; background: var(--card); border: 1px solid var(--line); }
    .row.done .t { text-decoration: line-through; color: var(--mut); }
    .handle { cursor: grab; color: var(--mut); display: grid; place-items: center; }
    .key { font-size: 12px; color: var(--mut); font-variant-numeric: tabular-nums; }
    .main { min-width: 0; display: grid; }
    .t { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; color: inherit; text-decoration: none; }
    .pts { font-size: 12px; font-weight: 600; font-variant-numeric: tabular-nums; white-space: nowrap; }
    .who { font-size: 12px; color: var(--mut); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .cap { margin: 0 0 10px; }
    .cap summary { cursor: pointer; padding: 4px 0; }
    .cp { display: grid; grid-template-columns: minmax(0, 150px) minmax(0, 1fr) auto; gap: 10px; align-items: center; min-height: 28px; }
    .stats { display: flex; flex-wrap: wrap; gap: 16px; margin: 4px 0 8px; }
    .stats b { font-size: 18px; font-variant-numeric: tabular-nums; display: block; }
    .cdk-drag-preview { box-shadow: var(--shadow); }
    .cdk-drag-placeholder { opacity: .4; }
    @media (max-width: 900px) { .layout { grid-template-columns: minmax(0, 1fr); } }
    @media (max-width: 767px) {
      .row { grid-template-columns: minmax(0, 1fr) auto 32px; grid-template-areas: "k p m" "x x m"; row-gap: 2px; padding: 8px 10px; }
      .row .handle { display: none; } .row .key { grid-area: k; } .row .main { grid-area: x; } .row .t { white-space: normal; }
      .row .pts { grid-area: p; } .row .mv { grid-area: m; }
      .sprint { padding: 14px; }
    }
  `,
  template: `
    @if (data(); as b) {
      <div class="mut small"><a routerLink="/app/projects">Projects</a> / <a [routerLink]="['/app/projects', id()]">{{ projectName() }}</a></div>
      <div class="page-head">
        <h1 class="grow">Backlog and sprint planning</h1>
        @if (b.canPlan) {
          <button appButton="primary" type="button" [disabled]="busy()" (click)="createSprint()"><app-icon name="plus" [size]="16" />Create sprint</button>
        }
      </div>
      <div class="layout" cdkDropListGroup>
        <div>
          @for (s of b.sprints; track s.id) {
            <section class="box sprint" [attr.aria-labelledby]="'sp-' + s.id">
              <div class="shead">
                <h2 [id]="'sp-' + s.id">{{ s.name }}</h2>
                <span class="mut small">{{ s.startDate | date: 'd MMM' }} – {{ s.endDate | date: 'd MMM' }} · {{ s.workingDays }} working days</span>
                <app-badge [tone]="s.status === 'Active' ? 'ok' : 'watch'">{{ s.status }}</app-badge>
                <span class="grow"></span>
                @if (b.canPlan) {
                  <button appButton type="button" (click)="edit(s)"><app-icon name="edit" [size]="16" />Edit sprint</button>
                  @if (s.status === 'Active') {
                    <button appButton="primary" type="button" (click)="complete(s)">Complete sprint</button>
                  } @else {
                    <button appButton="primary" type="button" [disabled]="busy() || hasActive()" [attr.title]="hasActive() ? 'Complete the active sprint first' : null" (click)="start(s)">Start sprint</button>
                  }
                }
              </div>
              @if (s.goal) {
                <div class="small" style="margin-bottom:6px"><span class="mut">Goal:</span> {{ s.goal }}</div>
              }
              @if (s.status === 'Active' && active(); as a) {
                <div class="stats">
                  <div><b>{{ a.committed }}</b><span class="mut small">Committed {{ unit(a) }}</span></div>
                  <div><b>{{ a.done }}</b><span class="mut small">Done</span></div>
                  <div><b>{{ a.remaining }}</b><span class="mut small">Remaining</span></div>
                  <div><b>{{ a.blocked }}</b><span class="mut small">Blocked</span></div>
                  <div><b>{{ a.workingDaysLeft }}</b><span class="mut small">Working days left</span></div>
                </div>
                <app-burndown [data]="a" style="margin-bottom:12px" />
              } @else {
                <div class="small">
                  {{ totalLabel(b, s) }}
                  @if (capacityPct(b, s); as pct) {
                    <span [class.mut]="pct <= 100" [style.color]="pct > 100 ? 'var(--block)' : null"> · {{ pct }}% of capacity{{ pct > 100 ? ' (over)' : '' }}</span>
                  }
                </div>
                @if (capacityPct(b, s); as pct) {
                  <div class="meter" [class.over]="pct > 100" role="meter" aria-label="Planned against capacity" [attr.aria-valuenow]="pct" aria-valuemin="0" aria-valuemax="100">
                    <span [style.width.%]="pct > 100 ? 100 : pct"></span>
                  </div>
                }
              }
              @if (capacity(s); as c) {
                <details class="cap" [open]="c.over.length > 0">
                  <summary><span [style.color]="c.planned > c.available ? 'var(--block)' : null">{{ c.planned }} of {{ c.available }} h committed</span>@if (c.over.length) {&ngsp;<app-badge tone="block">{{ c.over.length }} over capacity</app-badge>}</summary>
                  @for (p of s.load; track p.userId) {
                    <div class="cp">
                      <span class="t">{{ p.name }}{{ p.leaveDays ? ' · ' + p.leaveDays + ' days off' : '' }}</span>
                      <div class="meter" [class.over]="p.planned > p.available" style="margin:0"><span [style.width.%]="p.planned > p.available ? 100 : (p.percent ?? 0)"></span></div>
                      <span class="num small" [style.color]="p.planned > p.available ? 'var(--block)' : null">{{ p.planned }} / {{ p.available }} h{{ p.planned > p.available ? ' (over)' : '' }}</span>
                    </div>
                  }
                </details>
              }
              <div class="list" [class.empty]="!s.tickets.length" cdkDropList [cdkDropListData]="s.id" [cdkDropListDisabled]="!b.canPlan || narrow()" (cdkDropListDropped)="drop($any($event))" [attr.aria-label]="'Tickets in ' + s.name">
                @for (t of s.tickets; track t.id) {
                  <ng-container [ngTemplateOutlet]="row" ngTemplateOutletInjector="outlet" [ngTemplateOutletContext]="{ $implicit: t, sprintId: s.id }" />
                } @empty {
                  {{ b.canPlan ? 'Drag tickets here, or use Move to on a backlog ticket.' : 'No tickets yet.' }}
                }
              </div>
            </section>
          } @empty {
            <section class="box sprint mut">No sprints yet.{{ b.canPlan ? ' Create one to start planning.' : '' }}</section>
          }

          <section class="box sprint" aria-labelledby="bl-head">
            <div class="shead">
              <h2 id="bl-head">Backlog</h2>
              <span class="mut small">{{ b.backlog.length }} ticket{{ b.backlog.length === 1 ? '' : 's' }}{{ b.canPlan ? ' · drag to rank; drag into a sprint above' : '' }}</span>
            </div>
            <div class="list" [class.empty]="!b.backlog.length" cdkDropList [cdkDropListData]="null" [cdkDropListDisabled]="!b.canPlan || narrow()" (cdkDropListDropped)="drop($any($event))" aria-label="Backlog tickets">
              @for (t of b.backlog; track t.id) {
                <ng-container [ngTemplateOutlet]="row" ngTemplateOutletInjector="outlet" [ngTemplateOutletContext]="{ $implicit: t, sprintId: null }" />
              } @empty {
                The backlog is empty.
              }
            </div>
          </section>
        </div>

        <aside class="box stack" style="padding:16px;gap:10px">
          <b>Capacity</b>
          <div class="mut small">
            @if (b.capacity !== null) {
              Average done in the last completed sprints: <b>{{ b.capacity }} points</b>. A warning shows above 100%.
            } @else {
              Capacity appears after the first completed sprint (average points done).
            }
          </div>
          <div class="mut small">Hours: weekly capacity of each person in the sprint, less holidays, leave and focus time. Only tickets with hours count.</div>
          <b>Settings</b>
          <div class="mut small">New sprints are {{ b.lengthDays }} days. Unfinished tickets: {{ carryLabel(b.carryOver) }}.</div>
          <a appButton [routerLink]="['/app/projects', id(), 'settings', 'sprints']" style="align-self:start"><app-icon name="settings" [size]="16" />Sprint settings</a>
        </aside>
      </div>

      <!-- Stamp with ngTemplateOutletInjector="outlet": cdkDrag must find the cdkDropList around the outlet, not around this template. -->
      <ng-template #row let-t let-sprintId="sprintId">
        <div class="row" [class.done]="t.done" cdkDrag [cdkDragData]="t">
          <span class="handle" cdkDragHandle aria-hidden="true"><app-icon name="menu" [size]="16" /></span>
          <span class="key">{{ t.key }}</span>
          <span class="main">
            <a class="t" [routerLink]="['/app/tickets', t.key]">{{ t.title }}@if (t.blocked) {&ngsp;<app-badge tone="late">Blocked</app-badge>}</a>
            <span class="who">{{ t.assigneeName ?? 'Unassigned' }}@if (sprintId && t.statusName) { · {{ t.statusName }}}</span>
          </span>
          <span class="pts" [title]="t.offScale ? 'Not on the current point scale' : ''">
            {{ estimate(b, t) }}@if (t.offScale) {&ngsp;<app-badge tone="watch">off scale</app-badge>}
          </span>
          @if (b.canPlan) {
            <button appButton="icon" class="mv" type="button" [cdkMenuTriggerFor]="moveMenu" [attr.aria-label]="'Move ' + t.key + ' to'"><app-icon name="dots" [size]="16" /></button>
            <ng-template #moveMenu>
              <div cdkMenu class="menu">
                <div class="menu-head"><b>Move to</b></div>
                @for (s of b.sprints; track s.id) {
                  @if (s.id !== sprintId) {
                    <button cdkMenuItem class="menu-item" type="button" (click)="moveTo(t, s.id, 'end')">{{ s.name }}</button>
                  }
                }
                @if (sprintId) {
                  <button cdkMenuItem class="menu-item" type="button" (click)="moveTo(t, null, 'top')">Backlog</button>
                } @else {
                  <button cdkMenuItem class="menu-item" type="button" (click)="moveTo(t, null, 'top')">Top of backlog</button>
                  <button cdkMenuItem class="menu-item" type="button" (click)="moveTo(t, null, 'end')">Bottom of backlog</button>
                }
              </div>
            </ng-template>
          }
        </div>
      </ng-template>
    } @else if (error()) {
      <div class="alert" role="alert">{{ error() }}</div>
    } @else {
      <div class="mut">Loading…</div>
    }
  `,
})
export class Backlog {
  /** Project id (route param). */
  readonly id = input.required<string>();
  /** Sprints API client. */
  private readonly api = inject(SprintsApi);
  /** Tickets API client (moves). */
  private readonly tickets = inject(TicketsApi);
  /** Projects API client (name for the breadcrumb). */
  private readonly projects = inject(ProjectsApi);
  /** Opens dialogs. */
  private readonly overlays = inject(Overlays);
  /** Shows toast messages. */
  private readonly toasts = inject(Toasts);

  /** Backlog and open sprints; null while loading. */
  protected readonly data = signal<BacklogData | null>(null);
  /** The running sprint with its burndown. */
  protected readonly active = signal<ActiveSprint | null>(null);
  /** Project name for the breadcrumb. */
  protected readonly projectName = signal('');
  /** Error text; null when none. */
  protected readonly error = signal<string | null>(null);
  /** True while a request runs. */
  protected readonly busy = signal(false);
  /** Phones: drag is off (it fights scrolling); the Move to menu moves tickets. */
  protected readonly narrow = signal(false);
  /** True when a sprint is running (only one may be active). */
  protected readonly hasActive = computed(() => !!this.data()?.sprints.some((s) => s.status === 'Active'));

  /** Loads on route change and after a new ticket, and follows the phone breakpoint. */
  constructor() {
    effect(() => {
      this.tickets.created();
      void this.load(this.id());
    });
    const mq = matchMedia('(max-width: 767px)');
    this.narrow.set(mq.matches);
    const onChange = (e: MediaQueryListEvent) => this.narrow.set(e.matches);
    mq.addEventListener('change', onChange);
    inject(DestroyRef).onDestroy(() => mq.removeEventListener('change', onChange));
  }

  /**
   * Estimate shown on a row, in the project's mode.
   * @param b The backlog (estimate mode).
   * @param t The ticket.
   */
  protected estimate(b: BacklogData, t: BacklogTicket): string {
    const pts = t.points === null ? '' : `${t.points} pt${t.points === 1 ? '' : 's'}`;
    const hrs = t.hours === null ? '' : `${t.hours} h`;
    return (b.estimates === 'PointsOnly' ? pts : b.estimates === 'HoursOnly' ? hrs : [pts, hrs].filter(Boolean).join(' · ')) || '–';
  }

  /**
   * "planned 21 points · 30 h" line for a sprint.
   * @param b The backlog (estimate mode).
   * @param s The sprint.
   */
  protected totalLabel(b: BacklogData, s: PlannedSprint): string {
    const parts = [b.estimates !== 'HoursOnly' ? `${s.points} points` : '', b.estimates !== 'PointsOnly' ? `${s.hours} h` : ''].filter(Boolean);
    return `${s.tickets.length} ticket${s.tickets.length === 1 ? '' : 's'} · planned ${parts.join(' · ')}`;
  }

  /**
   * Hours of a sprint against everyone's capacity; null while nobody has time or work in it.
   * @param s The sprint.
   */
  protected capacity(s: PlannedSprint): { planned: number; available: number; over: string[] } | null {
    const sum = (pick: (p: PlannedSprint['load'][number]) => number) => Math.round(s.load.reduce((t, p) => t + pick(p), 0) * 10) / 10;
    return s.load.length ? { planned: sum((p) => p.planned), available: sum((p) => p.available), over: s.load.filter((p) => p.planned > p.available).map((p) => p.name) } : null;
  }

  /**
   * Planned points as % of capacity; null without capacity or in hours-only projects.
   * @param b The backlog.
   * @param s The sprint.
   */
  protected capacityPct(b: BacklogData, s: PlannedSprint): number | null {
    return b.estimates === 'HoursOnly' ? null : loadPercent(s.points, b.capacity);
  }

  /**
   * Unit label for the active sprint stats.
   * @param a The active sprint.
   */
  protected unit(a: ActiveSprint): string {
    return a.unit === 'hours' ? 'hours' : 'points';
  }

  /**
   * Text for the carry-over rule.
   * @param rule The project's rule.
   */
  protected carryLabel(rule: string): string {
    return rule === 'NextSprint' ? 'move to the next sprint' : rule === 'Backlog' ? 'back to the backlog' : 'ask each time';
  }

  /**
   * Drag-drop into a sprint or the backlog, at the drop position.
   * @param e The CDK drop event (container data = sprint id or null).
   */
  protected async drop(e: CdkDragDrop<string | null, string | null, BacklogTicket>): Promise<void> {
    const target = e.container.data;
    const list = this.listOf(target).filter((t) => t.id !== e.item.data.id);
    const rank = rankBetween(list[e.currentIndex - 1]?.rank, list[e.currentIndex]?.rank);
    await this.save(e.item.data, target, rank, e.previousContainer.data !== target);
  }

  /**
   * Menu move (keyboard and phones): to a sprint's end, or the top/bottom of the backlog.
   * @param t The ticket.
   * @param target Sprint id, or null for the backlog.
   * @param where Top or end of the target list.
   */
  protected async moveTo(t: BacklogTicket, target: string | null, where: 'top' | 'end'): Promise<void> {
    const list = this.listOf(target).filter((x) => x.id !== t.id);
    const rank = where === 'top' ? rankBetween(undefined, list[0]?.rank) : rankBetween(list.at(-1)?.rank, undefined);
    await this.save(t, target, rank, (this.sprintOf(t) ?? null) !== target);
  }

  /** Plans the next sprint from the project's settings. */
  protected async createSprint(): Promise<void> {
    await this.run(async () => {
      const s = await this.api.create(this.id());
      this.toasts.show(`${s.name} planned.`);
    });
  }

  /**
   * Starts a planned sprint.
   * @param s The sprint.
   */
  protected async start(s: PlannedSprint): Promise<void> {
    await this.run(async () => {
      await this.api.start(this.id(), s.id);
      this.toasts.show(`${s.name} started.`);
    });
  }

  /**
   * Opens Edit sprint; reloads after a save.
   * @param s The sprint.
   */
  protected edit(s: PlannedSprint): void {
    this.overlays
      .openDialog<boolean, EditSprintData, EditSprint>(EditSprint, { projectId: this.id(), sprint: s }, `Edit ${s.name}`)
      .closed.subscribe((saved) => {
        if (saved) {
          this.toasts.show(`${s.name} saved.`);
          void this.load(this.id());
        }
      });
  }

  /**
   * Opens Complete sprint; reloads after.
   * @param s The active sprint.
   */
  protected complete(s: PlannedSprint): void {
    const b = this.data()!;
    const next = b.sprints.find((x) => x.status === 'Planned')?.name ?? null;
    this.overlays
      .openDialog<string | null, CompleteSprintData, CompleteSprint>(
        CompleteSprint,
        { projectId: this.id(), sprint: s, unfinished: s.tickets.filter((t) => !t.done).length, next, rule: b.carryOver },
        `Complete ${s.name}`,
      )
      .closed.subscribe((message) => {
        if (message) {
          this.toasts.show(message);
          void this.load(this.id());
        }
      });
  }

  /**
   * Tickets of a sprint, or the backlog.
   * @param sprintId Sprint id, or null.
   */
  private listOf(sprintId: string | null): BacklogTicket[] {
    const b = this.data()!;
    return sprintId ? (b.sprints.find((s) => s.id === sprintId)?.tickets ?? []) : b.backlog;
  }

  /**
   * Sprint a ticket is in now; null for the backlog.
   * @param t The ticket.
   */
  private sprintOf(t: BacklogTicket): string | null {
    return this.data()!.sprints.find((s) => s.tickets.some((x) => x.id === t.id))?.id ?? null;
  }

  /**
   * Saves a move (sprint and/or rank) and reloads.
   * @param t The ticket.
   * @param sprintId Target sprint, or null for the backlog.
   * @param rank New rank.
   * @param sprintChanged True when the ticket changes sprint.
   */
  private async save(t: BacklogTicket, sprintId: string | null, rank: number, sprintChanged: boolean): Promise<void> {
    await this.run(() => this.tickets.update(t.id, sprintChanged ? { sprintId, rank } : { rank }));
  }

  /**
   * Runs a call with busy state and error toast, then reloads.
   * @param call The API call.
   */
  private async run(call: () => Promise<unknown>): Promise<void> {
    this.busy.set(true);
    try {
      await call();
    } catch (e) {
      this.toasts.show(problem(e).title);
    } finally {
      this.busy.set(false);
      await this.load(this.id());
    }
  }

  /**
   * Loads the backlog, the active sprint and the project name.
   * @param id The project id.
   */
  private async load(id: string): Promise<void> {
    try {
      const [b, a, p] = await Promise.all([this.api.backlog(id), this.api.active(id), this.projects.get(id)]);
      this.data.set(b);
      this.active.set(a);
      this.projectName.set(p.name);
      localStorage.setItem(LAST_PROJECT_KEY, id);
    } catch (e) {
      this.error.set(problem(e).status === 404 ? 'This project doesn’t exist or you don’t have access.' : problem(e).title);
    }
  }
}
