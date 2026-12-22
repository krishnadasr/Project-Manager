import { CdkDrag, CdkDragDrop, CdkDragHandle, CdkDropList, CdkDropListGroup } from '@angular/cdk/drag-drop';
import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { problem } from '../../core/api/api';
import { AuthService, OrgRole, ROLE_LABEL } from '../../core/auth/auth.service';
import { Avatar, Badge } from '../../shared/ui/avatar-badge';
import { Button, Field } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { Toasts } from '../../shared/ui/toast';
import { TreeRow, canReportTo, orgTree } from './org-tree';
import { PeopleApi, PersonRow, Team } from './people.api';

/** People directory and org chart (canvas MobileMembers, Teams; FR-2.1, FR-2.4). */
@Component({
  selector: 'app-people',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CdkDrag, CdkDragHandle, CdkDropList, CdkDropListGroup, RouterLink, Avatar, Badge, Button, Field, Icon],
  styles: `
    .filters { display: flex; flex-wrap: wrap; gap: 8px; margin: 12px 0 14px; }
    .filters input { flex: 1 1 220px; max-width: 360px; }
    .filters select { width: auto; min-width: 140px; }
    .cards { display: grid; grid-template-columns: repeat(auto-fill, minmax(260px, 1fr)); gap: 12px; }
    .p { display: grid; grid-template-columns: 44px minmax(0, 1fr); gap: 2px 12px; padding: 14px; color: inherit; text-decoration: none; align-content: start; }
    .p:hover { border-color: var(--pri); }
    .p app-avatar { grid-row: span 3; }
    .p span { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .tags { display: flex; flex-wrap: wrap; gap: 4px; margin-top: 4px; }
    .tree { padding: 8px; }
    .node { display: flex; align-items: center; gap: 8px; min-height: 48px; padding: 4px 8px; border-radius: 12px; margin-left: calc(var(--d) * 26px); background: var(--card); }
    .node + .node { margin-top: 2px; }
    .node:hover { background: var(--pri-soft); }
    .node .who { flex-grow: 1; min-width: 0; overflow: hidden; text-overflow: ellipsis; }
    .node a { color: inherit; font-weight: 600; text-decoration: none; }
    .node select { width: 190px; flex-shrink: 0; }
    .fold { width: 32px; flex-shrink: 0; }
    .handle { cursor: grab; color: var(--mut); display: grid; place-items: center; width: 24px; flex-shrink: 0; }
    .drop.cdk-drop-list-dragging .node { outline: 2px solid var(--pri); }
    .cdk-drag-preview { box-shadow: var(--shadow); }
    .cdk-drag-placeholder { opacity: .4; }
    @media (max-width: 767px) {
      .filters input { flex-basis: 100%; max-width: none; } .filters select { flex: 1 1 40%; min-width: 0; }
      .node { margin-left: calc(min(var(--d), 5) * 14px); padding: 4px; } .handle { display: none; }
      .node select { width: 116px; }
    }
  `,
  template: `
    <div class="page-head">
      <h1 class="grow">People</h1>
      @if (auth.can('org.admin')) {
        <a appButton routerLink="/app/admin/members"><app-icon name="settings" [size]="16" />Manage people</a>
      }
    </div>
    <div class="seg glass" role="tablist" aria-label="View" style="align-self:start;width:max-content">
      <button type="button" role="tab" [attr.aria-selected]="view() !== 'chart'" (click)="show(null)">Directory</button>
      <button type="button" role="tab" [attr.aria-selected]="view() === 'chart'" (click)="show('chart')">Org chart</button>
    </div>

    @if (error()) {
      <div class="alert" role="alert" style="margin-top:12px">{{ error() }}</div>
    } @else if (people(); as all) {
      @if (view() !== 'chart') {
        <div class="filters">
          <input appField type="search" placeholder="Name, title or skill" aria-label="Search people" [value]="text()" (input)="text.set($any($event.target).value)" />
          <select appField aria-label="Team" (change)="team.set($any($event.target).value)">
            <option value="">All teams</option>
            @for (t of teams(); track t.id) {
              <option [value]="t.id">{{ t.name }}</option>
            }
          </select>
          <select appField aria-label="Role" (change)="role.set($any($event.target).value)">
            <option value="">All roles</option>
            @for (r of roles; track r) {
              <option [value]="r">{{ label[r] }}</option>
            }
          </select>
        </div>
        <div class="cards">
          @for (p of shown(); track p.userId) {
            <a class="box p" [routerLink]="['/app/people', p.userId]">
              <app-avatar [name]="p.name" [size]="44" />
              <span><b>{{ p.name }}</b>@if (p.onLeave) { <app-badge tone="watch">On leave</app-badge>}</span>
              <span class="mut small">{{ p.title || label[p.role] }}</span>
              <span class="mut small">{{ teamNames(p) || 'No team' }}</span>
            </a>
          } @empty {
            <div class="mut">Nobody matches. Clear a filter to see more people.</div>
          }
        </div>
      } @else {
        <p class="mut small" style="margin:12px 0">
          {{ canMove() ? 'Drag someone onto their manager, or use the list on their line.' : 'Who reports to whom. An Org Admin can change it.' }}
        </p>
        <section class="box tree" aria-label="Org chart" cdkDropListGroup>
          @for (r of tree(); track r.person.userId) {
            <div class="drop" cdkDropList [cdkDropListData]="r.person.userId" [cdkDropListSortingDisabled]="true" [cdkDropListDisabled]="!canMove()" (cdkDropListDropped)="drop($event)">
              <div class="node" [style.--d]="r.depth" cdkDrag [cdkDragData]="r.person.userId">
                @if (canMove()) {
                  <span class="handle" cdkDragHandle aria-hidden="true"><app-icon name="menu" [size]="16" /></span>
                }
                <span class="fold">
                  @if (r.reports) {
                    <button appButton="icon" type="button" style="width:32px;height:32px" [attr.aria-expanded]="!closed().has(r.person.userId)" [attr.aria-label]="'Reports of ' + r.person.name" (click)="fold(r)">
                      <app-icon [name]="closed().has(r.person.userId) ? 'chevronRight' : 'chevronDown'" [size]="16" />
                    </button>
                  }
                </span>
                <app-avatar [name]="r.person.name" [size]="32" aria-hidden="true" />
                <span class="who"><a [routerLink]="['/app/people', r.person.userId]">{{ r.person.name }}</a><div class="mut small">{{ r.person.title || label[r.person.role] }}{{ r.reports ? ' · ' + r.reports + (r.reports === 1 ? ' report' : ' reports') : '' }}</div></span>
                @if (canMove()) {
                  <select appField [attr.aria-label]="'Manager of ' + r.person.name" (change)="move(r.person.userId, $any($event.target).value || null)">
                    <option value="" [selected]="!r.person.reportsToUserId">No manager</option>
                    @for (o of all; track o.userId) {
                      @if (o.userId !== r.person.userId) {
                        <option [value]="o.userId" [selected]="o.userId === r.person.reportsToUserId">{{ o.name }}</option>
                      }
                    }
                  </select>
                }
              </div>
            </div>
          }
        </section>
      }
    } @else {
      <div class="mut" style="margin-top:12px">Loading…</div>
    }
  `,
})
export class People {
  /** 'chart' for the org chart (query param). */
  readonly view = input<string>();
  /** People API client. */
  private readonly api = inject(PeopleApi);
  /** Shows toast messages. */
  private readonly toasts = inject(Toasts);
  /** Router, for the view in the address. */
  private readonly router = inject(Router);
  /** Signed-in user. */
  protected readonly auth = inject(AuthService);
  /** Org role labels. */
  protected readonly label = ROLE_LABEL;
  /** Role filter options. */
  protected readonly roles: OrgRole[] = ['Owner', 'Admin', 'Member', 'Guest'];
  /** Everyone; null while loading. */
  protected readonly people = signal<PersonRow[] | null>(null);
  /** Active teams. */
  protected readonly teams = signal<Team[]>([]);
  /** Error text to show; null when none. */
  protected readonly error = signal<string | null>(null);
  /** Search text. */
  protected readonly text = signal('');
  /** Picked team id. */
  protected readonly team = signal('');
  /** Picked role. */
  protected readonly role = signal('');
  /** People whose reports are folded away. */
  protected readonly closed = signal<ReadonlySet<string>>(new Set());
  /** True when the user may change managers. */
  protected readonly canMove = computed(() => this.auth.can('org.members.manage'));
  /** Org chart lines. */
  protected readonly tree = computed(() => orgTree(this.people() ?? [], this.closed()));
  /** Directory after the filters. */
  protected readonly shown = computed(() => {
    const q = this.text().trim().toLowerCase();
    return (this.people() ?? []).filter(
      (p) =>
        (!q || [p.name, p.email, p.title ?? '', ...p.skills].some((s) => s.toLowerCase().includes(q))) &&
        (!this.team() || p.teams.some((t) => t.id === this.team())) &&
        (!this.role() || p.role === this.role()),
    );
  });

  /** Loads people and teams. */
  constructor() {
    void this.load();
  }

  /**
   * Directory or org chart, kept in the address.
   * @param view 'chart' or null.
   */
  protected show(view: 'chart' | null): void {
    void this.router.navigate([], { queryParams: { view }, replaceUrl: true });
  }

  /**
   * "Mobile, Platform".
   * @param p The person.
   */
  protected teamNames(p: PersonRow): string {
    return p.teams.map((t) => t.name).join(', ');
  }

  /**
   * Folds or unfolds someone's reports.
   * @param r The line.
   */
  protected fold(r: TreeRow): void {
    const next = new Set(this.closed());
    if (!next.delete(r.person.userId)) next.add(r.person.userId);
    this.closed.set(next);
  }

  /**
   * Dropped on someone: they become the manager.
   * @param e The drop.
   */
  protected drop(e: CdkDragDrop<string>): void {
    if (e.container !== e.previousContainer) void this.move(e.item.data as string, e.container.data);
  }

  /**
   * Changes a manager; a loop is refused here and by the server.
   * @param userId Who moves.
   * @param managerId The new manager, or null.
   */
  protected async move(userId: string, managerId: string | null): Promise<void> {
    const all = this.people()!;
    const name = (id: string) => all.find((p) => p.userId === id)?.name ?? '';
    if (managerId && !canReportTo(all, userId, managerId)) {
      this.toasts.show(`${name(managerId)} already reports to ${name(userId)}, so this would make a loop.`);
      this.people.set(null); // Puts the select back.
    } else {
      try {
        await this.api.setManager(userId, managerId);
        this.toasts.show(managerId ? `${name(userId)} now reports to ${name(managerId)}.` : `${name(userId)} has no manager now.`);
      } catch (e) {
        this.toasts.show(problem(e).title);
      }
    }
    await this.load();
  }

  /** Reads people and teams. */
  private async load(): Promise<void> {
    try {
      const [people, teams] = await Promise.all([this.api.list(), this.api.teams().catch(() => [])]);
      this.teams.set(teams.filter((t) => !t.archived));
      this.people.set(people);
      this.error.set(null);
    } catch (e) {
      this.error.set(problem(e).title);
    }
  }
}
