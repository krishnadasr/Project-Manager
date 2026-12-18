import { CdkDrag, CdkDragDrop, CdkDragHandle, CdkDropList, moveItemInArray } from '@angular/cdk/drag-drop';
import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { problem } from '../../core/api/api';
import { AuthService } from '../../core/auth/auth.service';
import { Avatar, Badge } from '../../shared/ui/avatar-badge';
import { Button, Field } from '../../shared/ui/button';
import { Icon, IconName } from '../../shared/ui/icon';
import { Overlays } from '../../shared/ui/overlays';
import { Toasts } from '../../shared/ui/toast';
import { ArchiveDialog } from './archive-dialog';
import { ESTIMATES } from './create-project';
import { CATEGORIES, Category, Estimates, OrgPerson, PROJECT_ROLES, Project, ProjectMember, ProjectRole, ProjectsApi, Visibility, roleLabel } from './projects.api';

/** Settings tabs (some are coming soon). */
const TABS: { id: string; label: string; icon: IconName; soon?: boolean }[] = [
  { id: 'general', label: 'General', icon: 'settings' },
  { id: 'members', label: 'Members', icon: 'workload' },
  { id: 'workflow', label: 'Workflow', icon: 'workflow' },
  { id: 'sprints', label: 'Sprints', icon: 'calendar', soon: true },
  { id: 'fields', label: 'Fields', icon: 'sliders', soon: true },
  { id: 'estimation', label: 'Estimation', icon: 'flag', soon: true },
  { id: 'archive', label: 'Archive', icon: 'archive' },
];

interface StatusDraft {
  id: string | null;
  name: string;
  category: Category;
  wipLimit: number | null;
  tickets?: number;
}

/** Canvas ProjectSettings: PSGeneral, PSMembers, PSWorkflow, PSArchive (FR-3.2, 3.3, 3.5, 3.7). Read-only without permission. */
@Component({
  selector: 'app-project-settings',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, RouterLink, DatePipe, CdkDropList, CdkDrag, CdkDragHandle, Avatar, Badge, Button, Field, Icon],
  styles: `
    .layout { display: grid; grid-template-columns: minmax(0, 1fr) 280px; gap: 16px; align-items: start; }
    section.box { padding: 18px; margin-bottom: 16px; }
    h2 { font-size: 16px; margin-bottom: 12px; }
    .grid2 { display: grid; grid-template-columns: 2fr 1fr; gap: 12px; }
    .grid3 { display: grid; grid-template-columns: repeat(3, 1fr); gap: 12px; margin-top: 12px; }
    .status { display: grid; grid-template-columns: 24px minmax(0, 1fr) 150px 90px 36px 36px; gap: 8px; align-items: center; padding: 6px 0; background: transparent; }
    .handle { cursor: grab; color: var(--mut); display: grid; place-items: center; }
    .cdk-drag-preview { background: var(--card); border-radius: 12px; box-shadow: var(--shadow); padding: 6px; }
    .cdk-drag-placeholder { opacity: 0.4; }
    .preview { display: flex; gap: 8px; overflow-x: auto; }
    .col { flex: 0 0 120px; min-height: 80px; padding: 8px; border-radius: 10px; background: var(--pri-soft); font-size: 12px; font-weight: 600; }
    .deleted { display: grid; gap: 8px; padding: 10px; border-radius: 10px; background: color-mix(in srgb, var(--block) 8%, transparent); margin-top: 10px; }
    .person { display: flex; align-items: center; gap: 10px; }
    @media (max-width: 1200px) { .grid3 { grid-template-columns: 1fr 1fr; } }
    @media (max-width: 900px) {
      .layout { grid-template-columns: minmax(0, 1fr); }
      .grid2, .grid3 { grid-template-columns: 1fr; }
      .status { grid-template-columns: 24px minmax(0, 1fr) minmax(0, 1fr) 36px; grid-template-areas: "h n n d" ". c w i"; padding: 8px 0; border-top: 1px solid var(--line); }
      .status .handle { grid-area: h; } .status .nm { grid-area: n; } .status .del { grid-area: d; }
      .status .cat { grid-area: c; } .status .wip { grid-area: w; } .status .ins { grid-area: i; }
    }
  `,
  template: `
    @if (project(); as p) {
      <div class="mut small"><a routerLink="/projects">Projects</a> / <a [routerLink]="['/projects', p.id]">{{ p.name }}</a> /</div>
      <div class="page-head">
        <h1>Project settings</h1>
        @if (p.archivedAt) {
          <app-badge tone="late">Archived · read-only</app-badge>
        }
      </div>
      <nav class="tabs" aria-label="Project settings">
        @for (t of tabs; track t.id) {
          <a appButton [appButton]="t.id === tab() ? 'primary' : ''" [routerLink]="['/projects', p.id, 'settings', t.id]" [attr.aria-current]="t.id === tab() ? 'page' : null">
            <app-icon [name]="t.icon" [size]="16" />{{ t.label }}
          </a>
        }
      </nav>

      @switch (tab()) {
        @case ('general') {
          <form class="layout" [formGroup]="general" (ngSubmit)="saveGeneral()">
            <div>
              <section class="box">
                <h2>Details</h2>
                <div class="grid2">
                  <label class="label">Project name <input appField formControlName="name" required /></label>
                  <label class="label"
                    >Key <input appField formControlName="key" maxlength="10" style="text-transform:uppercase" />
                    <span class="small">Changing the key renumbers nothing: old links like {{ p.key }}-1 keep working.</span>
                  </label>
                </div>
                <label class="label" style="margin-top:12px">Description <textarea appField formControlName="description" rows="3"></textarea></label>
                <div class="grid3">
                  <label class="label"
                    >Project lead
                    <select appField formControlName="leadUserId">
                      <option value="">Nobody</option>
                      @for (o of orgPeople(); track o.userId) {
                        <option [value]="o.userId">{{ o.name }}</option>
                      }
                    </select>
                  </label>
                  <label class="label">Start date <input appField type="date" formControlName="startDate" /></label>
                  <label class="label">Target end <input appField type="date" formControlName="targetEnd" /></label>
                </div>
              </section>
              <section class="box">
                <h2>Visibility and planning</h2>
                <div class="grid3" style="margin-top:0">
                  <label class="label"
                    >Who can see it
                    <select appField formControlName="visibility">
                      <option value="Org">Everyone in {{ auth.me()?.orgName }}</option>
                      <option value="Members">Members only</option>
                    </select>
                  </label>
                  <label class="label"
                    >Sprint length
                    <select appField formControlName="sprintLengthWeeks">
                      @for (w of [1, 2, 3, 4]; track w) {
                        <option [value]="w">{{ w }} week{{ w > 1 ? 's' : '' }}</option>
                      }
                    </select>
                  </label>
                  <label class="label"
                    >Estimates
                    <select appField formControlName="estimates">
                      @for (e of estimates; track e.value) {
                        <option [value]="e.value">{{ e.label }}</option>
                      }
                    </select>
                  </label>
                </div>
                <div class="later" style="margin-top:12px">Icon and colour, blocker escalation and time-logging rules come later.</div>
              </section>
              @if (error()) {
                <div class="alert" role="alert">{{ error() }}</div>
              }
              @if (canEdit()) {
                <div class="row-wrap" style="justify-content:flex-end">
                  <button appButton type="button" (click)="resetGeneral()">Cancel</button>
                  <button appButton="primary" type="submit" [disabled]="busy()"><app-icon name="check" [size]="16" />Save changes</button>
                </div>
              }
            </div>
            <aside class="box" style="padding:16px">
              <b>About</b>
              <div class="mut small" style="margin-top:6px">{{ canEdit() ? 'Project Managers and Org Admins can edit these settings.' : 'You can view these settings. A Project Manager can change them.' }}</div>
            </aside>
          </form>
        }

        @case ('members') {
          <div class="layout">
            <div>
              @if (canManage()) {
                <div class="row-wrap" style="margin-bottom:12px">
                  <input appField class="grow" list="org-people-s" placeholder="Add people by name, or invite by email" aria-label="Add people by name, or invite by email" [value]="who()" (input)="who.set($any($event.target).value)" (keydown.enter)="addMember()" />
                  <datalist id="org-people-s">
                    @for (o of orgPeople(); track o.userId) {
                      <option [value]="o.email">{{ o.name }}</option>
                    }
                  </datalist>
                  <select appField aria-label="Role for the new person" [value]="newRole()" (change)="newRole.set($any($event.target).value)">
                    @for (r of roles; track r.value) {
                      <option [value]="r.value">{{ r.label }}</option>
                    }
                  </select>
                  <button appButton="primary" type="button" (click)="addMember()"><app-icon name="plus" [size]="16" />Add</button>
                </div>
              }
              <section class="box" style="padding:0;overflow:hidden">
                <table class="table">
                  <thead><tr><th>Person</th><th>Project role</th><th>Status</th><th><span class="sr-only">Actions</span></th></tr></thead>
                  <tbody>
                    @for (m of members(); track m.id) {
                      <tr>
                        <td><span class="person"><app-avatar [name]="m.pending ? '@' : m.name" [size]="28" /><span>{{ m.pending ? m.email : m.name }}<div class="mut small">{{ m.pending ? 'Invited' : m.email }}</div></span></span></td>
                        <td data-label="Role">
                          @if (canManage()) {
                            <select appField [attr.aria-label]="'Project role for ' + m.name" (change)="setRole(m, $any($event.target).value)">
                              @for (r of roles; track r.value) {
                                <option [value]="r.value" [selected]="r.value === m.role">{{ r.label }}</option>
                              }
                            </select>
                          } @else {
                            {{ roleLabel(m.role) }}
                          }
                        </td>
                        <td data-label="Status"><app-badge [tone]="m.pending ? 'watch' : 'ok'">{{ m.pending ? 'Invite pending' : 'Active' }}</app-badge></td>
                        <td>
                          @if (canManage()) {
                            <span class="row-wrap" style="justify-content:flex-end">
                              @if (m.pending) {
                                <button appButton="flat" type="button" (click)="resend(m)">Resend</button>
                              }
                              <button appButton="icon" type="button" [attr.aria-label]="'Remove ' + m.name" (click)="removeMember(m)"><app-icon name="close" [size]="16" /></button>
                            </span>
                          }
                        </td>
                      </tr>
                    }
                  </tbody>
                </table>
              </section>
            </div>
            <aside class="box stack" style="padding:16px;gap:8px">
              <b>What each role can do</b>
              <div><b class="small">Project Manager</b><div class="mut small">All settings, members, workflow, archive</div></div>
              <div><b class="small">Team Lead</b><div class="mut small">Plan, assign, unblock</div></div>
              <div><b class="small">Developer</b><div class="mut small">Work on tickets</div></div>
              <div><b class="small">Tester</b><div class="mut small">Test, log bugs</div></div>
              <div><b class="small">Viewer</b><div class="mut small">Read only</div></div>
              <div class="mut small">A project needs at least one Project Manager.</div>
            </aside>
          </div>
        }

        @case ('workflow') {
          <div class="layout">
            <div>
              <section class="box">
                <div cdkDropList (cdkDropListDropped)="drop($event)" [cdkDropListDisabled]="!canEdit()" aria-label="Statuses in order">
                  @for (s of drafts(); track s; let i = $index) {
                    <div class="status" cdkDrag>
                      <span class="handle" cdkDragHandle aria-hidden="true"><app-icon name="menu" [size]="16" /></span>
                      <input appField class="nm" [value]="s.name" [attr.aria-label]="'Status ' + (i + 1) + ' name'" [disabled]="!canEdit()" (input)="edit(i, { name: $any($event.target).value })" maxlength="40" />
                      <select appField class="cat" [attr.aria-label]="'Category of ' + s.name" [disabled]="!canEdit()" (change)="edit(i, { category: $any($event.target).value })">
                        @for (c of categories; track c.value) {
                          <option [value]="c.value" [selected]="c.value === s.category">{{ c.label }}</option>
                        }
                      </select>
                      <input appField class="wip" type="number" min="1" max="999" placeholder="WIP –" [value]="s.wipLimit ?? ''" [attr.aria-label]="'WIP limit of ' + s.name" [disabled]="!canEdit()" (input)="edit(i, { wipLimit: +$any($event.target).value || null })" />
                      @if (canEdit()) {
                        <button appButton="icon" class="ins" type="button" [attr.aria-label]="'Add a status after ' + s.name" title="Insert below" (click)="insert(i + 1)"><app-icon name="plus" [size]="16" /></button>
                        <button appButton="icon" class="del" type="button" [attr.aria-label]="'Delete status ' + s.name" (click)="remove(i)"><app-icon name="close" [size]="16" /></button>
                      }
                    </div>
                  }
                </div>
                @if (canEdit()) {
                  <button appButton type="button" style="margin-top:8px" (click)="insert(drafts().length)"><app-icon name="plus" [size]="16" />Add status</button>
                }
                @for (d of deletions(); track d.id) {
                  <div class="deleted">
                    <span><b>{{ d.name }}</b> will be deleted. Move its tickets to:</span>
                    <select appField [attr.aria-label]="'Move tickets from ' + d.name + ' to'" (change)="moveTo(d.id, $any($event.target).value)">
                      <option value="">Choose a status…</option>
                      @for (k of keptExisting(); track k.id) {
                        <option [value]="k.id" [selected]="k.id === d.moveToId">{{ k.name }}</option>
                      }
                    </select>
                  </div>
                }
              </section>
              <section class="box">
                <h2>Board preview</h2>
                <div class="preview">
                  @for (s of drafts(); track s) {
                    <div class="col">{{ s.name || '(unnamed)' }}@if (s.wipLimit) { <span class="mut">· WIP {{ s.wipLimit }}</span>}</div>
                  }
                </div>
              </section>
              @if (error()) {
                <div class="alert" role="alert">{{ error() }}</div>
              }
              @if (canEdit()) {
                <div class="row-wrap" style="justify-content:flex-end">
                  <button appButton type="button" (click)="resetWorkflow()">Cancel</button>
                  <button appButton="primary" type="button" [disabled]="busy()" (click)="saveWorkflow()"><app-icon name="check" [size]="16" />Save changes</button>
                </div>
              }
            </div>
            <aside class="box stack" style="padding:16px;gap:8px">
              <b>Rules</b>
              <div class="mut small">Each status belongs to a category (To do, In progress, Done) so dashboards and the Pulse strip keep working.</div>
              <div class="mut small">Deleting a status asks where to move its tickets first.</div>
              <div class="mut small">Transition rules come after launch.</div>
            </aside>
          </div>
        }

        @case ('archive') {
          <section class="box stack" style="max-width:640px">
            @if (!p.archivedAt) {
              <h2>Archive this project</h2>
              <div class="mut">The project becomes read-only and leaves boards and dashboards. Nothing is deleted, and it can be restored at any time.</div>
              @if (p.permissions.includes('project.archive')) {
                <button appButton="danger" type="button" style="align-self:start" (click)="archive()"><app-icon name="archive" [size]="16" />Archive project</button>
              }
            } @else {
              <h2>Archived {{ p.archivedAt | date: 'd MMM y' }}</h2>
              <div class="mut">The project is read-only. Restore it to work on it again.</div>
              @if (p.permissions.includes('project.archive')) {
                <button appButton="primary" type="button" style="align-self:start" (click)="restore()">Restore project</button>
              }
              @if (p.orgRole === 'Owner') {
                <hr style="border:0;border-top:1px solid var(--line);width:100%" />
                <b>Delete for good</b>
                <div class="mut small">Org Owner only, 30 days after archiving. Available from {{ p.canDeleteAt | date: 'd MMM y' }}.</div>
                <button appButton="danger" type="button" style="align-self:start" [disabled]="!canDeleteNow()" (click)="deleteForGood()">Delete project for good</button>
              }
            }
          </section>
        }

        @default {
          <div class="later" style="max-width:640px;padding:16px">{{ tabLabel() }} settings: Coming in January.</div>
        }
      }
    } @else if (error()) {
      <div class="alert" role="alert">{{ error() }}</div>
    } @else {
      <div class="mut">Loading…</div>
    }
  `,
})
export class ProjectSettings {
  /** Project id (route param). */
  readonly id = input.required<string>();
  /** Selected tab (route param). */
  readonly tab = input('general');
  /** Signed-in user and auth calls. */
  protected readonly auth = inject(AuthService);
  /** Projects API client. */
  private readonly api = inject(ProjectsApi);
  /** Shows toast messages. */
  private readonly toasts = inject(Toasts);
  /** Opens dialogs and side panels. */
  private readonly overlays = inject(Overlays);
  /** Router, for navigation. */
  private readonly router = inject(Router);
  /** Tabs, for the template. */
  protected readonly tabs = TABS;
  /** Project role options. */
  protected readonly roles = PROJECT_ROLES;
  /** Status category options. */
  protected readonly categories = CATEGORIES;
  /** Estimate options. */
  protected readonly estimates = ESTIMATES;
  /** Role → display label, for the template. */
  protected readonly roleLabel = roleLabel;

  /** The project; null while loading. */
  protected readonly project = signal<Project | null>(null);
  /** Project seats. */
  protected readonly members = signal<ProjectMember[]>([]);
  /** Org members who can be added. */
  protected readonly orgPeople = signal<OrgPerson[]>([]);
  /** True while a request is running (disables buttons). */
  protected readonly busy = signal(false);
  /** Error text to show; null when none. */
  protected readonly error = signal<string | null>(null);
  /** Name or email typed in the add-person box. */
  protected readonly who = signal('');
  /** Role for the next person added. */
  protected readonly newRole = signal<ProjectRole>('Developer');
  /** Workflow statuses being edited. */
  protected readonly drafts = signal<StatusDraft[]>([]);
  /** Removed saved statuses and where their tickets go. */
  protected readonly deletions = signal<{ id: string; name: string; moveToId: string | null }[]>([]);

  /** True when the user may edit settings. */
  protected readonly canEdit = computed(() => this.project()?.permissions.includes('project.settings.edit') ?? false);
  /** True when the user may manage members. */
  protected readonly canManage = computed(() => this.project()?.permissions.includes('project.members.manage') ?? false);
  /** Label of the selected tab. */
  protected readonly tabLabel = computed(() => TABS.find((t) => t.id === this.tab())?.label ?? '');
  /** Saved statuses still in the list (targets for deleted ones). */
  protected readonly keptExisting = computed(() => this.drafts().filter((d): d is StatusDraft & { id: string } => d.id !== null));
  /** True once the 30 days after archiving have passed. */
  protected readonly canDeleteNow = computed(() => {
    const at = this.project()?.canDeleteAt;
    return !!at && new Date(at).getTime() <= Date.now();
  });

  /** General tab form. */
  protected readonly general = inject(FormBuilder).nonNullable.group({
    name: [''],
    key: [''],
    description: [''],
    leadUserId: [''],
    startDate: [''],
    targetEnd: [''],
    visibility: ['Org' as Visibility],
    sprintLengthWeeks: [2],
    estimates: ['PointsAndHours' as Estimates],
  });

  /** Loads the project whenever the route id changes. */
  constructor() {
    effect(() => {
      const id = this.id();
      void this.load(id);
    });
  }

  /** Puts the General form back to the saved values. */
  protected resetGeneral(): void {
    const p = this.project();
    if (!p) return;
    this.general.reset({
      name: p.name,
      key: p.key,
      description: p.description ?? '',
      leadUserId: p.leadUserId ?? '',
      startDate: p.startDate ?? '',
      targetEnd: p.targetEnd ?? '',
      visibility: p.visibility,
      sprintLengthWeeks: p.sprintLengthWeeks,
      estimates: p.estimates,
    });
    if (this.canEdit()) this.general.enable();
    else this.general.disable();
  }

  /** Saves the General tab. */
  protected async saveGeneral(): Promise<void> {
    const f = this.general.getRawValue();
    await this.run(
      () =>
        this.api.update(this.id(), {
          ...f,
          key: f.key.trim().toUpperCase(),
          sprintLengthWeeks: +f.sprintLengthWeeks,
          leadUserId: f.leadUserId || null,
          startDate: f.startDate || null,
          targetEnd: f.targetEnd || null,
        }),
      'Settings saved.',
    );
  }

  /** Adds the typed org member, or invites the email. */
  protected async addMember(): Promise<void> {
    const text = this.who().trim().toLowerCase();
    if (!text) return;
    const person = this.orgPeople().find((o) => o.email === text || o.name.toLowerCase() === text);
    const body = person ? { userId: person.userId, role: this.newRole() } : { email: text, role: this.newRole() };
    if (await this.run(() => this.api.addMember(this.id(), body), person ? `${person.name} added.` : `Invite sent to ${text}.`)) {
      this.who.set('');
    }
  }

  /**
   * Changes a seat's role.
   * @param m The seat.
   * @param role The new role.
   */
  protected setRole(m: ProjectMember, role: ProjectRole): Promise<boolean> {
    return this.run(() => this.api.setRole(this.id(), m.id, role), `${m.name} is now ${roleLabel(role)}.`);
  }

  /**
   * Removes a seat.
   * @param m The seat.
   */
  protected removeMember(m: ProjectMember): Promise<boolean> {
    return this.run(() => this.api.removeMember(this.id(), m.id), `${m.name} removed from the project.`);
  }

  /**
   * Sends a pending seat's invite again.
   * @param m The seat.
   */
  protected resend(m: ProjectMember): Promise<boolean> {
    return this.run(() => this.api.resend(this.id(), m.id), `Invite sent again to ${m.email}.`);
  }

  // Workflow editor
  /**
   * Reorders the status list after a drag.
   * @param e The CDK drop event.
   */
  protected drop(e: CdkDragDrop<unknown>): void {
    this.drafts.update((l) => {
      const copy = [...l];
      moveItemInArray(copy, e.previousIndex, e.currentIndex);
      return copy;
    });
  }

  /**
   * Changes one status draft.
   * @param i Row index.
   * @param change Fields to change.
   */
  protected edit(i: number, change: Partial<StatusDraft>): void {
    this.drafts.update((l) => l.map((s, j) => (j === i ? { ...s, ...change } : s)));
  }

  /**
   * Adds a "New status" row.
   * @param at Row index to insert at.
   */
  protected insert(at: number): void {
    this.drafts.update((l) => [...l.slice(0, at), { id: null, name: 'New status', category: 'InProgress' as Category, wipLimit: null }, ...l.slice(at)]);
  }

  /**
   * Removes a status; a saved one must name where its tickets go.
   * @param i Row index.
   */
  protected remove(i: number): void {
    const s = this.drafts()[i];
    this.drafts.update((l) => l.filter((_, j) => j !== i));
    if (s.id) {
      this.deletions.update((d) => [...d, { id: s.id!, name: s.name, moveToId: null }]);
    }
    // A target that is itself deleted must be chosen again.
    this.deletions.update((d) => d.map((x) => (x.moveToId === s.id ? { ...x, moveToId: null } : x)));
  }

  /**
   * Sets where a deleted status's tickets go.
   * @param id The deleted status id.
   * @param to Target status id; empty clears it.
   */
  protected moveTo(id: string, to: string): void {
    this.deletions.update((d) => d.map((x) => (x.id === id ? { ...x, moveToId: to || null } : x)));
  }

  /** Throws away workflow edits. */
  protected resetWorkflow(): void {
    this.drafts.set((this.project()?.statuses ?? []).map((s) => ({ id: s.id, name: s.name, category: s.category, wipLimit: s.wipLimit })));
    this.deletions.set([]);
    this.error.set(null);
  }

  /** Saves the status list once every deletion has a target. */
  protected async saveWorkflow(): Promise<void> {
    if (this.deletions().some((d) => !d.moveToId)) {
      this.error.set('Choose where to move the tickets of each deleted status.');
      return;
    }
    await this.run(
      () =>
        this.api.saveWorkflow(this.id(), {
          statuses: this.drafts().map((s) => ({ id: s.id, name: s.name, category: s.category, wipLimit: s.wipLimit })),
          deletions: this.deletions().map((d) => ({ id: d.id, moveToId: d.moveToId })),
        }),
      'Workflow saved.',
    );
  }

  /** Opens the Archive dialog; reloads after. */
  protected archive(): void {
    const p = this.project()!;
    this.overlays
      .openDialog<boolean, object, ArchiveDialog>(ArchiveDialog, { id: p.id, key: p.key, name: p.name }, 'Archive project')
      .closed.subscribe((done) => {
        if (done) {
          this.toasts.show(`${p.name} archived.`);
          void this.load(p.id);
        }
      });
  }

  /** Restores the archived project. */
  protected restore(): Promise<boolean> {
    return this.run(() => this.api.restore(this.id()), 'Project restored.');
  }

  /** Asks, deletes the project for good and goes to Projects. */
  protected async deleteForGood(): Promise<void> {
    const p = this.project()!;
    if (!confirm(`Delete ${p.name} for good? This cannot be undone.`)) return;
    if (await this.run(() => this.api.deleteForGood(p.id), `${p.name} deleted.`, false)) {
      await this.router.navigateByUrl('/projects');
    }
  }

  /**
   * Runs a call with busy state, toast and error text; true on success.
   * @param call The API call.
   */
  private async run(call: () => Promise<unknown>, done: string, reload = true): Promise<boolean> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await call();
      this.toasts.show(done);
      if (reload) await this.load(this.id());
      return true;
    } catch (e) {
      this.error.set(problem(e).title);
      this.toasts.show(problem(e).title);
      return false;
    } finally {
      this.busy.set(false);
    }
  }

  /**
   * Loads the project, its seats and org people.
   * @param id The project id.
   */
  private async load(id: string): Promise<void> {
    try {
      const [p, members, people] = await Promise.all([this.api.get(id), this.api.members(id), this.api.orgPeople().catch(() => [])]);
      this.project.set(p);
      this.members.set(members);
      this.orgPeople.set(people);
      this.resetGeneral();
      this.resetWorkflow();
    } catch (e) {
      this.error.set(problem(e).status === 404 ? 'This project doesn’t exist or you don’t have access.' : problem(e).title);
    }
  }
}
