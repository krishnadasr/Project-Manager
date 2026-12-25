import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { toSignal } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { problem } from '../../core/api/api';
import { AuthService } from '../../core/auth/auth.service';
import { Avatar } from '../../shared/ui/avatar-badge';
import { Button, Field } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { Estimates, OrgPerson, PROJECT_ROLES, ProjectRole, ProjectsApi, Template, Visibility, WorkflowTemplate, roleLabel } from './projects.api';

interface Seat {
  userId?: string;
  email?: string;
  name: string;
  role: ProjectRole;
}

/** Project templates. Their starting statuses come from the server (an org can change them). */
export const TEMPLATES: { value: Template; name: string; hint: string }[] = [
  { value: 'Scrum', name: 'Scrum', hint: 'Sprints, backlog, burn-up' },
  { value: 'Kanban', name: 'Kanban', hint: 'Continuous flow, WIP limits' },
  { value: 'BugTracking', name: 'Bug tracking', hint: 'Triage, severity, QA columns' },
  { value: 'Generic', name: 'Generic', hint: 'Simple to do / doing / done' },
  { value: 'Blank', name: 'Blank', hint: 'Start empty' },
];
/** Estimate options. */
export const ESTIMATES: { value: Estimates; label: string }[] = [
  { value: 'PointsAndHours', label: 'Points and hours' },
  { value: 'PointsOnly', label: 'Points only' },
  { value: 'HoursOnly', label: 'Hours only' },
];

/** Canvas CreateProject (FR-3.1, 3.2, 3.3, 3.5). The creator becomes Project Manager. */
@Component({
  selector: 'app-create-project',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, RouterLink, Avatar, Button, Field, Icon],
  styles: `
    .layout { display: grid; grid-template-columns: minmax(0, 1fr) 300px; gap: 16px; align-items: start; }
    section.box { padding: 18px; margin-bottom: 16px; }
    h2 { display: flex; align-items: center; gap: 10px; font-size: 16px; margin-bottom: 12px; }
    .n { display: grid; place-items: center; width: 24px; height: 24px; border-radius: 50%; background: var(--pri-soft); color: var(--pri); font-size: 12px; }
    .templates { display: grid; grid-template-columns: repeat(5, minmax(0, 1fr)); gap: 10px; }
    .tpl { display: flex; flex-direction: column; gap: 4px; padding: 12px; text-align: left; cursor: pointer; border-radius: 12px;
      border: 1px solid var(--line); background: var(--field); color: var(--ink); font: inherit; }
    .tpl[aria-checked='true'] { border-color: var(--pri); box-shadow: 0 0 0 2px var(--pri-soft); }
    .grid2 { display: grid; grid-template-columns: 2fr 1fr; gap: 12px; }
    .grid3 { display: grid; grid-template-columns: 1fr 1fr 1fr; gap: 12px; margin-top: 12px; }
    .seat { display: flex; align-items: center; gap: 10px; padding: 8px 0; border-top: 1px solid var(--line); }
    .chips { display: flex; flex-wrap: wrap; gap: 6px; align-items: center; }
    .summary { position: sticky; top: 16px; padding: 18px; display: grid; gap: 10px; }
    .summary dl { display: grid; grid-template-columns: auto 1fr; gap: 6px 12px; margin: 0; }
    .summary dt { color: var(--mut); }
    .summary dd { margin: 0; }
    .radio { display: flex; gap: 10px; align-items: start; padding: 8px 0; }
    @media (max-width: 1100px) { .templates { grid-template-columns: repeat(3, minmax(0, 1fr)); } }
    @media (max-width: 1200px) { .grid3 { grid-template-columns: 1fr 1fr; } }
    @media (max-width: 900px) {
      .layout { grid-template-columns: 1fr; }
      .summary { position: static; }
      .grid2, .grid3 { grid-template-columns: 1fr; }
      .templates { grid-template-columns: 1fr 1fr; }
    }
  `,
  template: `
    <div class="mut small"><a routerLink="/app/projects">Projects</a></div>
    <div class="page-head"><h1>Create project</h1></div>
    <form class="layout" [formGroup]="form" (ngSubmit)="create()" novalidate>
      <div>
        <section class="box" aria-labelledby="s1">
          <h2 id="s1"><span class="n">1</span>Choose a template</h2>
          <div class="templates" role="radiogroup" aria-labelledby="s1">
            @for (t of templates; track t.value) {
              <button type="button" class="tpl" role="radio" [attr.aria-checked]="v().template === t.value" (click)="form.controls.template.setValue(t.value)">
                <b>{{ t.name }}</b><span class="mut small">{{ t.hint }}</span>
              </button>
            }
          </div>
        </section>

        <section class="box" aria-labelledby="s2">
          <h2 id="s2"><span class="n">2</span>Details</h2>
          <div class="grid2">
            <label class="label">Project name <input appField formControlName="name" (input)="nameChanged()" placeholder="Mobile app" required /></label>
            <label class="label"
              >Key <input appField formControlName="key" (input)="keyTouched = true" maxlength="10" style="text-transform:uppercase" required />
              <span class="small">Tickets will be {{ keyUpper() || 'KEY' }}-1, {{ keyUpper() || 'KEY' }}-2 …</span>
            </label>
          </div>
          <label class="label" style="margin-top:12px"
            >Description (optional) <textarea appField formControlName="description" rows="2" placeholder="What this project delivers, in a line or two"></textarea>
          </label>
          <div class="grid3">
            <label class="label"
              >Project lead (Project Manager)
              <select appField formControlName="leadUserId">
                @for (p of people(); track p.userId) {
                  <option [value]="p.userId">{{ p.name }}</option>
                }
              </select>
            </label>
            <label class="label">Start date <input appField type="date" formControlName="startDate" /></label>
            <div class="label">
              Sprint length
              <div class="seg" role="radiogroup" aria-label="Sprint length">
                @for (w of [1, 2, 3, 4]; track w) {
                  <button type="button" role="radio" [attr.aria-checked]="v().sprintLengthWeeks === w" (click)="form.controls.sprintLengthWeeks.setValue(w)">{{ w }}w</button>
                }
              </div>
            </div>
          </div>
          <div class="label" style="margin-top:12px">
            Estimates
            <div class="seg" role="radiogroup" aria-label="Estimates">
              @for (e of estimates; track e.value) {
                <button type="button" role="radio" [attr.aria-checked]="v().estimates === e.value" (click)="form.controls.estimates.setValue(e.value)">{{ e.label }}</button>
              }
            </div>
          </div>
        </section>

        <section class="box" aria-labelledby="s3">
          <h2 id="s3"><span class="n">3</span>Workflow</h2>
          <div class="chips">
            @for (s of statuses(); track s; let last = $last) {
              <span class="pill">{{ s }}</span>
              @if (!last) {
                <app-icon name="chevronRight" [size]="14" class="mut" />
              }
            }
          </div>
          <div class="mut small" style="margin-top:8px">From the {{ templateName() }} template. Add, rename or reorder statuses later in Project settings → Workflow.</div>
        </section>

        <section class="box" aria-labelledby="s4">
          <h2 id="s4"><span class="n">4</span>People</h2>
          <div class="row-wrap">
            <input appField class="grow" list="org-people" placeholder="Add people by name, or invite by email" aria-label="Add people by name, or invite by email" [value]="who()" (input)="who.set($any($event.target).value)" (keydown.enter)="$event.preventDefault(); addSeat()" />
            <datalist id="org-people">
              @for (p of people(); track p.userId) {
                <option [value]="p.email">{{ p.name }}</option>
              }
            </datalist>
            <select appField aria-label="Role for the new person" [value]="newRole()" (change)="newRole.set($any($event.target).value)">
              @for (r of roles; track r.value) {
                <option [value]="r.value">{{ r.label }}</option>
              }
            </select>
            <button appButton type="button" (click)="addSeat()"><app-icon name="plus" [size]="16" />Add</button>
          </div>
          @if (seatError()) {
            <div class="error" role="alert">{{ seatError() }}</div>
          }
          <div style="margin-top:10px">
            <div class="seat"><app-avatar [name]="auth.me()?.name ?? '?'" [size]="28" /><div class="grow">{{ auth.me()?.name }} <span class="mut small">(you)</span></div><span class="mut">Project Manager</span></div>
            @for (s of seats(); track s.email ?? s.userId; let i = $index) {
              <div class="seat">
                <app-avatar [name]="s.name" [size]="28" />
                <div class="grow">{{ s.name }}@if (!s.userId) {<div class="mut small">Invite will be sent</div>}</div>
                <select appField [attr.aria-label]="'Role for ' + s.name" (change)="setSeatRole(i, $any($event.target).value)">
                  @for (r of roles; track r.value) {
                    <option [value]="r.value" [selected]="r.value === s.role">{{ r.label }}</option>
                  }
                </select>
                <button appButton="icon" type="button" [attr.aria-label]="'Remove ' + s.name" (click)="removeSeat(i)"><app-icon name="close" [size]="16" /></button>
              </div>
            }
          </div>
        </section>

        <section class="box" aria-labelledby="s5">
          <h2 id="s5"><span class="n">5</span>Who can see it</h2>
          <label class="radio"><input type="radio" formControlName="visibility" value="Org" /><span>Everyone in {{ auth.me()?.orgName }} can view<br /><span class="mut small">Only members can edit tickets</span></span></label>
          <label class="radio"><input type="radio" formControlName="visibility" value="Members" /><span>Private: members only<br /><span class="mut small">Hidden from everyone else</span></span></label>
        </section>
      </div>

      <aside class="box summary" aria-label="Summary">
        <div class="row-wrap"><span class="avatar" style="--size:36px;border-radius:10px">{{ keyUpper() || '?' }}</span><div><b>{{ v().name || 'New project' }}</b><div class="mut small">Key {{ keyUpper() || '—' }} · {{ templateName() }}</div></div></div>
        <dl>
          <dt>Lead</dt><dd>{{ leadName() }}</dd>
          <dt>Statuses</dt><dd>{{ statuses().length || '—' }}</dd>
          <dt>People</dt><dd>{{ seats().length + 1 }}@if (invites()) { ({{ invites() }} invite{{ invites() > 1 ? 's' : '' }})}</dd>
          <dt>Visibility</dt><dd>{{ v().visibility === 'Org' ? 'Org can view' : 'Members only' }}</dd>
          <dt>Estimates</dt><dd>{{ estimateLabel() }}</dd>
        </dl>
        @if (error()) {
          <div class="alert" role="alert">{{ error() }}</div>
        }
        <button appButton="primary" type="submit" [disabled]="busy()"><app-icon name="check" [size]="16" />Create project</button>
        <a appButton routerLink="/app/projects">Cancel</a>
        <div class="mut small">Next: create the first ticket. You become Project Manager.</div>
      </aside>
    </form>
  `,
})
export class CreateProject implements OnInit {
  /** Signed-in user and auth calls. */
  protected readonly auth = inject(AuthService);
  /** Projects API client. */
  private readonly api = inject(ProjectsApi);
  /** Router, for navigation. */
  private readonly router = inject(Router);
  /** Templates, for the template. */
  protected readonly templates = TEMPLATES;
  /** Estimate options. */
  protected readonly estimates = ESTIMATES;
  /** Project role options. */
  protected readonly roles = PROJECT_ROLES;
  /** Create project form. */
  protected readonly form = inject(FormBuilder).nonNullable.group({
    template: ['Scrum' as Template],
    name: [''],
    key: [''],
    description: [''],
    leadUserId: [''],
    startDate: [''],
    sprintLengthWeeks: [2],
    estimates: ['PointsAndHours' as Estimates],
    visibility: ['Org' as Visibility],
  });
  /** Live form values as a signal. */
  protected readonly v = toSignal(this.form.valueChanges, { initialValue: this.form.getRawValue() });
  /** Org members who can be added or picked as lead. */
  protected readonly people = signal<OrgPerson[]>([]);
  /** People to add, with their roles. */
  protected readonly seats = signal<Seat[]>([]);
  /** Name or email typed in the add-person box. */
  protected readonly who = signal('');
  /** Role for the next person added. */
  protected readonly newRole = signal<ProjectRole>('Developer');
  /** Add-person error; null when none. */
  protected readonly seatError = signal<string | null>(null);
  /** True while a request is running (disables buttons). */
  protected readonly busy = signal(false);
  /** Error text to show; null when none. */
  protected readonly error = signal<string | null>(null);
  /** Starting statuses per template; empty until loaded. */
  private readonly workflows = signal<WorkflowTemplate[]>([]);
  /** True once the user edits the key (stops auto-suggest). */
  protected keyTouched = false;

  /** Key as it will be saved (trimmed, upper case). */
  protected readonly keyUpper = computed(() => (this.v().key ?? '').trim().toUpperCase());
  /** Statuses of the picked template. */
  protected readonly statuses = computed(() => this.workflows().find((w) => w.template === this.v().template)?.statuses.map((s) => s.name) ?? []);
  /** Name of the picked template. */
  protected readonly templateName = computed(() => TEMPLATES.find((t) => t.value === this.v().template)!.name);
  /** Label of the picked estimate option. */
  protected readonly estimateLabel = computed(() => ESTIMATES.find((e) => e.value === this.v().estimates)!.label);
  /** Name of the picked lead. */
  protected readonly leadName = computed(() => this.people().find((p) => p.userId === this.v().leadUserId)?.name ?? this.auth.me()?.name ?? '');
  /** How many added people get an email invite. */
  protected readonly invites = computed(() => this.seats().filter((s) => !s.userId).length);

  /** Loads org people and makes the user the default lead. */
  async ngOnInit(): Promise<void> {
    this.api.templates().then((t) => this.workflows.set(t), () => undefined); // only a preview: the form works without it
    this.people.set(await this.api.orgPeople());
    this.form.controls.leadUserId.setValue(this.auth.me()?.userId ?? '');
  }

  /** Suggests a key from the name until the user edits the key. */
  protected async nameChanged(): Promise<void> {
    const name = this.form.controls.name.value.trim();
    if (this.keyTouched || !name) {
      return;
    }
    const { key } = await this.api.suggestKey(name);
    if (!this.keyTouched && this.form.controls.name.value.trim() === name) {
      this.form.controls.key.setValue(key);
    }
  }

  /** Adds the typed person or email to the people list. */
  protected addSeat(): void {
    const text = this.who().trim().toLowerCase();
    const me = this.auth.me();
    const person = this.people().find((p) => p.email === text || p.name.toLowerCase() === text);
    const email = person?.email ?? text;
    this.seatError.set(null);
    if (!person && !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email)) {
      this.seatError.set('Pick someone from your organization or enter an email.');
      return;
    }
    if (email === me?.email || this.seats().some((s) => (s.email ?? '') === email)) {
      this.seatError.set('Already added.');
      return;
    }
    this.seats.update((l) => [...l, { userId: person?.userId, email, name: person?.name ?? email, role: this.newRole() }]);
    this.who.set('');
  }

  /**
   * Changes a listed person's role.
   * @param i Row index.
   * @param role The new role.
   */
  protected setSeatRole(i: number, role: ProjectRole): void {
    this.seats.update((l) => l.map((s, j) => (j === i ? { ...s, role } : s)));
  }

  /**
   * Removes a listed person.
   * @param i Row index.
   */
  protected removeSeat(i: number): void {
    this.seats.update((l) => l.filter((_, j) => j !== i));
  }

  /** Checks the form, creates the project and opens it. */
  protected async create(): Promise<void> {
    const f = this.form.getRawValue();
    if (!f.name.trim()) {
      this.error.set('Name the project.');
      return;
    }
    this.busy.set(true);
    this.error.set(null);
    try {
      const { id } = await this.api.create({
        ...f,
        key: f.key.trim().toUpperCase(),
        leadUserId: f.leadUserId || null,
        startDate: f.startDate || null,
        timeZone: Intl.DateTimeFormat().resolvedOptions().timeZone,
        people: this.seats().map((s) => (s.userId ? { userId: s.userId, role: s.role } : { email: s.email, role: s.role })),
      });
      await this.router.navigate(['/app/projects', id]);
    } catch (e) {
      this.error.set(problem(e).title);
    } finally {
      this.busy.set(false);
    }
  }

  /** Role → display label, for the template. */
  protected readonly roleLabel = roleLabel;
}
