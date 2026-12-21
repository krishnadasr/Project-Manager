import { CdkDrag, CdkDragDrop, CdkDropList, CdkDropListGroup } from '@angular/cdk/drag-drop';
import { CdkMenu, CdkMenuItem, CdkMenuTrigger } from '@angular/cdk/menu';
import { ChangeDetectionStrategy, Component, DestroyRef, computed, effect, inject, input, linkedSignal, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { problem } from '../../core/api/api';
import { AuthService } from '../../core/auth/auth.service';
import { Avatar, Badge } from '../../shared/ui/avatar-badge';
import { Button, Field } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { Overlays } from '../../shared/ui/overlays';
import { Toasts } from '../../shared/ui/toast';
import { SprintSummary, SprintsApi } from '../backlog/sprints.api';
import { Project, ProjectsApi, Status } from '../projects/projects.api';
import { CreateTicket, CreateTicketData } from '../tickets/create-ticket';
import { TicketPanel } from '../tickets/ticket-panel';
import { Person, TicketRow, TicketsApi, TYPES, typeLabel } from '../tickets/tickets.api';
import { CustomField, CustomFieldsApi, fieldFilters, matchesFilter } from '../tickets/custom-fields';
import { Milestone, MilestonesApi } from '../milestones/milestones.api';
import { GitApi, GitIndicator } from '../projects/git.api';
import { PRIORITIES } from '../tickets/tickets.api';

/** localStorage key of the last board opened. */
export const LAST_PROJECT_KEY = 'pm.board.lastProject';

/**
 * A rank between two neighbours (either may be missing).
 * @param before Rank of the card above, if any.
 * @param after Rank of the card below, if any.
 */
export function rankBetween(before?: number, after?: number): number {
  if (before === undefined && after === undefined) return 1;
  if (before === undefined) return after! - 1;
  if (after === undefined) return before + 1;
  return (before + after) / 2;
}

type SortKey = 'key' | 'title' | 'type' | 'status' | 'assignee' | 'points' | 'dueDate';

/** Canvas Board, ListView and MobileBoard (FR-5.1, FR-5.3). Project page: Board or List of its tickets. */
@Component({
  selector: 'app-project-board',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CdkDrag, CdkDropList, CdkDropListGroup, CdkMenu, CdkMenuItem, CdkMenuTrigger, RouterLink, Avatar, Badge, Button, Field, Icon],
  styleUrl: './project-board.scss',
  templateUrl: './project-board.html',
})
export class ProjectBoard {
  /** Project id (route param). */
  readonly id = input.required<string>();
  /** Board or list (query param). */
  readonly view = input<'board' | 'list'>('board');
  /** "1" = start with blocked only (links from the health card). */
  readonly blocked = input<string>();

  /** Projects API client. */
  private readonly projectsApi = inject(ProjectsApi);
  /** Tickets API client. */
  private readonly api = inject(TicketsApi);
  /** Sprints API client (board sprint filter). */
  private readonly sprintsApi = inject(SprintsApi);
  /** Opens dialogs and side panels. */
  private readonly overlays = inject(Overlays);
  /** Shows toast messages. */
  private readonly toasts = inject(Toasts);
  /** Router, for navigation. */
  private readonly router = inject(Router);
  /** Signed-in user and auth calls. */
  private readonly auth = inject(AuthService);
  /** Ticket type options for the filter. */
  protected readonly types = TYPES;
  /** Ticket type → display label, for the template. */
  protected readonly typeLabel = typeLabel;

  /** The project with its statuses and permissions; null while loading. */
  protected readonly project = signal<Project | null>(null);
  /** All tickets of the project. */
  protected readonly tickets = signal<TicketRow[]>([]);
  /** Project members (for assignee and @mentions). */
  protected readonly people = signal<Person[]>([]);
  /** Error text to show; null when none. */
  protected readonly error = signal<string | null>(null);

  // Filters
  protected readonly assignee = signal('');
  /** Type filter; empty = all. */
  protected readonly type = signal('');
  /** Label filter; empty = all. */
  protected readonly label = signal('');
  /** Show only blocked tickets. */
  protected readonly blockedOnly = linkedSignal(() => this.blocked() === '1');
  /** Sprint filter: '' = all tickets, 'none' = backlog, else a sprint id. Set to the active sprint on first load. */
  protected readonly sprint = signal<string | null>(null);
  /** Open (planned or active) sprints, for the filter. */
  protected readonly sprints = signal<SprintSummary[]>([]);
  /** Search text (title or key). */
  protected readonly q = signal('');
  /** Custom field filter, "fieldId|option"; empty = all. */
  protected readonly fieldFilter = signal('');
  /** The project's live custom fields. */
  protected readonly customFields = signal<CustomField[]>([]);
  /** Custom field filter choices. */
  protected readonly fieldChoices = computed(() => fieldFilters(this.customFields(), this.people()));
  /** Custom fields API client. */
  private readonly fieldsApi = inject(CustomFieldsApi);
  /** Milestone filter: '' = all, 'none' = no milestone, else a milestone id. */
  protected readonly milestone = signal('');
  /** The project's milestones and releases. */
  protected readonly milestones = signal<Milestone[]>([]);
  /** Milestones API client. */
  private readonly milestonesApi = inject(MilestonesApi);
  /** PR / build hint per ticket (FR-15.3). */
  protected readonly git = signal<ReadonlyMap<string, GitIndicator>>(new Map());
  private readonly gitApi = inject(GitApi);

  /**
   * Screen-reader text of a card's Git hint.
   * @param g The hint.
   */
  protected gitLabel(g: GitIndicator): string {
    return `Pull request ${g.pr}${g.build ? ', build ' + g.build : ''}`;
  }

  /** List view: ids of the selected rows (bulk edit). */
  protected readonly selected = signal<ReadonlySet<string>>(new Set());
  /** Priority options for bulk edit. */
  protected readonly priorities = PRIORITIES;
  /** List sort column and direction. */
  protected readonly sort = signal<{ key: SortKey; dir: 1 | -1 }>({ key: 'key', dir: -1 });

  /** Phones: one column at a time (swipe), cards move with the Move to menu instead of drag (canvas MobileBoard). */
  protected readonly narrow = signal(false);
  /** Column shown on phones; null = first. */
  protected readonly activeColumn = signal<string | null>(null);

  /** User id → name, for assignee labels. */
  private readonly names = computed(() => new Map(this.people().map((p) => [p.userId, p.name])));
  /** Every label used in the project, sorted (filter options). */
  protected readonly labels = computed(() => [...new Set(this.tickets().flatMap((t) => t.labels))].sort());

  /** Tickets that pass the search and filters. */
  protected readonly filtered = computed(() => {
    const q = this.q().trim().toLowerCase();
    const [assignee, type, label, blocked, sprint, field, milestone] = [this.assignee(), this.type(), this.label(), this.blockedOnly(), this.sprint(), this.fieldFilter(), this.milestone()];
    return this.tickets().filter(
      (t) =>
        (!assignee || (assignee === 'none' ? !t.assigneeUserId : t.assigneeUserId === assignee)) &&
        (!type || t.type === type) &&
        (!label || t.labels.includes(label)) &&
        (!blocked || !!t.blockedReason) &&
        (!sprint || (sprint === 'none' ? !t.sprintId : t.sprintId === sprint)) &&
        (!milestone || (milestone === 'none' ? !t.milestoneId : t.milestoneId === milestone)) &&
        matchesFilter(t.fields, field) &&
        (!q || t.title.toLowerCase().includes(q) || t.key.toLowerCase().includes(q)),
    );
  });

  /** Board columns: status, total count (for WIP) and filtered cards in rank order. */
  protected readonly columns = computed(() =>
    (this.project()?.statuses ?? []).map((status) => ({
      status,
      // WIP counts every ticket in the column, filters or not.
      total: this.tickets().filter((t) => t.statusId === status.id).length,
      items: this.filtered()
        .filter((t) => t.statusId === status.id)
        .sort((a, b) => a.rank - b.rank),
    })),
  );

  /** List view rows, sorted. */
  protected readonly rows = computed(() => {
    const { key, dir } = this.sort();
    const value = (t: TicketRow): string | number => {
      switch (key) {
        case 'key':
          return Number(t.key.split('-').pop());
        case 'status':
          return this.project()?.statuses.findIndex((s) => s.id === t.statusId) ?? 0;
        case 'assignee':
          return this.person(t.assigneeUserId) ?? '￿';
        case 'points':
          return t.points ?? -1;
        case 'dueDate':
          return t.dueDate ?? '9999';
        default:
          return t[key].toLowerCase();
      }
    };
    return [...this.filtered()].sort((a, b) => (value(a) < value(b) ? -dir : value(a) > value(b) ? dir : 0));
  });

  /** Loads the board when the project changes and tracks the phone layout. */
  constructor() {
    effect(() => void this.load(this.id()));
    const mq = matchMedia('(max-width: 767px)');
    this.narrow.set(mq.matches);
    const onChange = (e: MediaQueryListEvent) => this.narrow.set(e.matches);
    mq.addEventListener('change', onChange);
    inject(DestroyRef).onDestroy(() => mq.removeEventListener('change', onChange));
  }

  /**
   * True when the user has this project permission.
   * @param p Permission name.
   */
  protected can(p: string): boolean {
    return this.project()?.permissions.includes(p) ?? false;
  }

  /**
   * Same rule as the server: any ticket with transition.any, your own with transition.own.
   * @param t The ticket.
   */
  protected canMove(t: TicketRow): boolean {
    return this.can('ticket.transition.any') || (this.can('ticket.transition.own') && t.assigneeUserId === this.auth.me()?.userId);
  }

  /**
   * Display name of an assignee.
   * @param id User id, or null when unassigned.
   */
  protected person(id: string | null): string | undefined {
    return id ? (this.names().get(id) ?? 'Former member') : undefined;
  }

  /**
   * A status name, or "—".
   * @param id Status id.
   */
  protected statusName(id: string): string {
    return this.project()?.statuses.find((s) => s.id === id)?.name ?? '—';
  }

  /**
   * Badge tone for a status: "ok" when done, "watch" in progress.
   * @param id Status id.
   */
  protected tone(id: string): 'ok' | 'watch' | undefined {
    const c = this.project()?.statuses.find((s) => s.id === id)?.category;
    return c === 'Done' ? 'ok' : c === 'InProgress' ? 'watch' : undefined;
  }

  /**
   * Card meta line: "Bug · 3 pts · 4 h".
   * @param t The ticket.
   */
  protected estimate(t: TicketRow): string {
    const parts = [t.type === 'Bug' ? 'Bug' : '', t.points != null ? `${t.points} pt${t.points === 1 ? '' : 's'}` : '', t.hours != null ? `${t.hours} h` : ''];
    return parts.filter(Boolean).join(' · ');
  }

  /**
   * Whole days since the ticket was blocked.
   * @param t The ticket.
   */
  protected blockedDays(t: TicketRow): number {
    return t.blockedAt ? Math.max(0, Math.floor((Date.now() - Date.parse(t.blockedAt)) / 86_400_000)) : 0;
  }

  /**
   * Switches board/list (kept in the URL).
   * @param view Board or list.
   */
  protected setView(view: 'board' | 'list'): void {
    void this.router.navigate([], { queryParams: { view: view === 'board' ? null : view }, replaceUrl: true });
  }

  /**
   * Sorts the list by a column; again flips the direction.
   * @param key Column to sort by.
   */
  protected sortBy(key: SortKey): void {
    this.sort.update((s) => ({ key, dir: s.key === key ? (-s.dir as 1 | -1) : 1 }));
  }

  /**
   * aria-sort value for a column header.
   * @param key Column.
   */
  protected ariaSort(key: SortKey): string | null {
    const s = this.sort();
    return s.key === key ? (s.dir === 1 ? 'ascending' : 'descending') : null;
  }

  /**
   * Scrolls a column into view (phone column tabs).
   * @param statusId The column's status id.
   */
  protected showColumn(statusId: string): void {
    this.activeColumn.set(statusId);
    document.getElementById(`col-${statusId}`)?.scrollIntoView({ behavior: matchMedia('(prefers-reduced-motion: reduce)').matches ? 'auto' : 'smooth', inline: 'start', block: 'nearest' });
  }

  /**
   * Drag-drop end: places the card between its new neighbours.
   * @param event The CDK drop event.
   */
  protected drop(event: CdkDragDrop<Status, Status, TicketRow>): void {
    const t = event.item.data;
    const status = event.container.data;
    if (event.previousContainer === event.container && event.previousIndex === event.currentIndex) return;
    const others = this.columns()
      .find((c) => c.status.id === status.id)!
      .items.filter((x) => x.id !== t.id);
    const i = event.currentIndex;
    void this.move(t, status.id, rankBetween(others[i - 1]?.rank, others[i]?.rank));
  }

  /**
   * Move to menu (phones, keyboard): goes to the bottom of that column.
   * @param t The ticket.
   * @param statusId The target status id.
   */
  protected moveTo(t: TicketRow, statusId: string): void {
    const ranks = this.tickets()
      .filter((x) => x.statusId === statusId && x.id !== t.id)
      .map((x) => x.rank);
    void this.move(t, statusId, rankBetween(ranks.length ? Math.max(...ranks) : undefined, undefined));
  }

  /**
   * Optimistic: the card moves at once; on failure it goes back and a toast says why.
   * @param t The ticket.
   * @param statusId The target status id.
   * @param rank New position in the column.
   */
  async move(t: TicketRow, statusId: string, rank: number): Promise<void> {
    const before = this.tickets();
    this.tickets.update((list) => list.map((x) => (x.id === t.id ? { ...x, statusId, rank } : x)));
    try {
      await this.api.update(t.id, statusId === t.statusId ? { rank } : { statusId, rank });
    } catch (e) {
      this.tickets.set(before);
      this.toasts.show(problem(e).title);
    }
  }

  /**
   * Opens the ticket side panel; reloads when it closes.
   * @param t The ticket.
   */
  protected open(t: TicketRow): void {
    this.overlays.openSidePanel(TicketPanel, { key: t.key }, `Ticket ${t.key}`).closed.subscribe(() => void this.load(this.id()));
  }

  /**
   * Opens New ticket for this project; reloads after.
   * @param statusId Column to create in (optional).
   */
  protected newTicket(statusId?: string): void {
    this.overlays
      .openDialog<string, CreateTicketData, CreateTicket>(CreateTicket, { projectId: this.id(), statusId }, 'New ticket')
      .closed.subscribe(() => void this.load(this.id()));
  }

  /**
   * Milestone name, or "—".
   * @param id Milestone id.
   */
  protected milestoneName(id: string | null | undefined): string {
    return this.milestones().find((m) => m.id === id)?.name ?? '—';
  }

  /**
   * Selects or clears one row.
   * @param id Ticket id.
   * @param on Selected.
   */
  protected select(id: string, on: boolean): void {
    this.selected.update((s) => {
      const next = new Set(s);
      if (on) next.add(id);
      else next.delete(id);
      return next;
    });
  }

  /**
   * Selects every shown row, or none.
   * @param on Select all.
   */
  protected selectAll(on: boolean): void {
    this.selected.set(new Set(on ? this.rows().map((t) => t.id) : []));
  }

  /**
   * Applies the bulk bar's picks to the selected tickets; the server checks each one and says what it skipped.
   * @param form The bulk bar.
   */
  protected async bulkApply(form: HTMLFormElement): Promise<void> {
    const v = (name: string) => (form.elements.namedItem(name) as HTMLInputElement | HTMLSelectElement).value;
    const changes: Record<string, unknown> = {};
    const pick = (name: string, key: string) => {
      const value = v(name);
      if (value) changes[key] = value === 'none' ? null : value;
    };
    pick('statusId', 'statusId');
    pick('assigneeUserId', 'assigneeUserId');
    pick('priority', 'priority');
    pick('sprintId', 'sprintId');
    pick('milestoneId', 'milestoneId');
    if (v('labels').trim()) changes['labels'] = v('labels').split(',').map((l) => l.trim()).filter(Boolean);
    if (!Object.keys(changes).length) {
      this.toasts.show('Pick at least one change.');
      return;
    }
    try {
      const r = await this.api.bulk([...this.selected()], changes);
      const skipped = r.skipped.map((s) => `${s.key ?? 'a ticket'}: ${s.reason}`).join('; ');
      this.toasts.show(`${r.changed} changed${r.skipped.length ? `, ${r.skipped.length} skipped (${skipped})` : ''}.`);
      this.selected.set(new Set());
      form.reset();
      await this.load(this.id());
    } catch (e) {
      this.toasts.show(problem(e).title);
    }
  }

  /**
   * List view status change; keeps the rank.
   * @param t The ticket.
   * @param statusId The target status id.
   */
  protected async changeStatus(t: TicketRow, statusId: string): Promise<void> {
    await this.move(t, statusId, t.rank);
  }

  /**
   * Loads the project, its tickets and members.
   * @param id The project id.
   */
  private async load(id: string): Promise<void> {
    try {
      const [p, tickets, members, sprints] = await Promise.all([this.projectsApi.get(id), this.api.list(id), this.projectsApi.members(id), this.sprintsApi.list(id)]);
      this.sprints.set(sprints.filter((x) => x.status !== 'Completed'));
      // Once sprints exist the board shows the active sprint by default (plan Task 3); the user's choice then sticks.
      this.sprint.update((v) => v ?? sprints.find((x) => x.status === 'Active')?.id ?? '');
      this.project.set(p);
      this.tickets.set(tickets);
      this.people.set(members.filter((m) => m.userId).map((m) => ({ userId: m.userId!, name: m.name })));
      this.activeColumn.update((c) => c ?? p.statuses[0]?.id ?? null);
      void this.milestonesApi.list(id).then((m) => this.milestones.set(m), () => undefined);
      void this.gitApi.indicators(id).then((g) => this.git.set(new Map(g.map((x) => [x.ticketId, x]))), () => undefined);
      this.customFields.set((await this.fieldsApi.list(id).catch(() => ({ fields: [] as CustomField[] }))).fields.filter((f) => !f.deletedAt));
      localStorage.setItem(LAST_PROJECT_KEY, id);
    } catch (e) {
      this.error.set(problem(e).status === 404 ? 'This project doesn’t exist or you don’t have access.' : problem(e).title);
    }
  }
}
