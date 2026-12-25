import { DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';
import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal, viewChild } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { problem } from '../../core/api/api';
import { Button, Field } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { Toasts } from '../../shared/ui/toast';
import { Attachments } from '../drive/attachments';
import { ProjectRow, ProjectsApi, Status } from '../projects/projects.api';
import { CustomField, CustomFieldInputs, CustomFieldsApi, FieldValues, appliesTo, missingRequired } from './custom-fields';
import { AssigneeSelect } from '../workload/assignee-select';
import { TicketDraft } from '../workload/workload.api';
import { LabelPicker } from './labels';
import { RichText } from './rich-text';
import { PRIORITIES, Person, Priority, SEVERITIES, Severity, TYPES, TicketType, TicketsApi } from './tickets.api';

export interface CreateTicketData {
  projectId?: string;
  /** Parent ticket; epic = true puts a story, task or bug under an epic, else it is a sub-task. */
  parent?: { id: string; key: string; epic?: boolean };
  /** Board "+ Add" in a column: start in that status. */
  statusId?: string;
}

/** Canvas CreateTicket (dialog) and MobileCreateTicket (page at /tickets/new). FR-4.1, FR-4.2. */
@Component({
  selector: 'app-create-ticket',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, RouterLink, RichText, AssigneeSelect, Button, Field, Icon, Attachments, CustomFieldInputs, LabelPicker],
  styles: `
    .grid2 { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 12px; }
    .grid4 { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 12px; }
    .grid3 { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 12px; }
    .bug { display: grid; gap: 12px; padding: 12px; border-radius: 12px; background: color-mix(in srgb, var(--block) 6%, transparent); }
    .page { max-width: 760px; }
    .foot { display: flex; flex-wrap: wrap; gap: 10px; align-items: center; justify-content: flex-end; }
    @media (max-width: 640px) { .grid2, .grid3, .grid4 { grid-template-columns: 1fr 1fr; } }
  `,
  template: `
    <form class="stack" [class.page]="!ref" [class.box]="!ref" [style.padding.px]="ref ? 0 : 18" [formGroup]="form" (ngSubmit)="create()" novalidate>
      <div class="row-wrap">
        <h2 class="grow">{{ parent ? (parent.epic ? 'New ticket in epic ' : 'New sub-task of ') + parent.key : 'New ticket' }}</h2>
        @if (ref) {
          <button appButton="icon" type="button" aria-label="Close" (click)="ref.close()"><app-icon name="close" /></button>
        }
      </div>
      @if (projects().length === 0 && loaded()) {
        <div class="notice">You need a project where you can create tickets. <a routerLink="/app/projects">Go to Projects</a></div>
      }
      <div class="grid2">
        <label class="label"
          >Project
          <select appField formControlName="projectId" (change)="loadProject()">
            @for (p of projects(); track p.id) {
              <option [value]="p.id">{{ p.name }}</option>
            }
          </select>
        </label>
        <label class="label"
          >Type
          <select appField formControlName="type">
            @for (t of types(); track t.value) {
              <option [value]="t.value">{{ t.label }}</option>
            }
          </select>
        </label>
      </div>
      <label class="label">Title <input appField formControlName="title" placeholder="Short summary" maxlength="200" required /></label>
      <div class="label">Description <app-rich-text placeholder="Details, acceptance criteria" (changed)="description = $event" /></div>
      @if (v().type === 'Bug') {
        <div class="bug">
          <label class="label">Steps to reproduce <textarea appField formControlName="steps" rows="3"></textarea></label>
          <div class="grid2">
            <label class="label">Expected <textarea appField formControlName="expected" rows="2"></textarea></label>
            <label class="label">Actual <textarea appField formControlName="actual" rows="2"></textarea></label>
          </div>
          <div class="grid2">
            <label class="label">Environment <input appField formControlName="environment" placeholder="iOS 18, app 1.2.0" /></label>
            <label class="label"
              >Severity
              <select appField formControlName="severity">
                @for (s of severities; track s) {
                  <option [value]="s">{{ s }}</option>
                }
              </select>
            </label>
          </div>
        </div>
      }
      <div class="grid4">
        <label class="label"
          >Status
          <select appField formControlName="statusId">
            @for (s of statuses(); track s.id) {
              <option [value]="s.id">{{ s.name }}</option>
            }
          </select>
        </label>
        <div class="label"
          >Assignee
          <app-assignee-select [projectId]="v().projectId ?? data?.projectId ?? ''" [ticket]="draft()" [people]="people()" [value]="v().assigneeUserId || null" (changed)="form.controls.assigneeUserId.setValue($event ?? '')" />
        </div>
        <label class="label"
          >Priority
          <select appField formControlName="priority">
            @for (p of priorities; track p) {
              <option [value]="p">{{ p }}</option>
            }
          </select>
        </label>
        <label class="label">Story points <input appField type="number" min="0" step="0.5" formControlName="points" /></label>
      </div>
      <div class="grid3">
        <label class="label">Estimate (hours) <input appField type="number" min="0" step="0.25" formControlName="hours" /></label>
        <label class="label">Due date <input appField type="date" formControlName="dueDate" /></label>
        <div class="label">Labels <app-label-picker [projectId]="v().projectId ?? ''" [value]="v().labels ?? []" (changed)="form.controls.labels.setValue($event)" /></div>
      </div>
      @if (shownFields().length) {
        <app-custom-field-inputs [fields]="shownFields()" [values]="fieldValues()" [people]="people()" (changed)="fieldValues.set({ ...fieldValues(), ...$event })" />
      }
      @if (canAttach() && v().projectId; as projectId) {
        <div class="label">Attachments</div>
        <app-attachments [projectId]="projectId" [canAdd]="true" />
      }
      @if (error()) {
        <div class="alert" role="alert">{{ error() }}</div>
      }
      <div class="foot">
        <label class="check grow"><input type="checkbox" [checked]="another()" (change)="another.set(!another())" /> Create another</label>
        <button appButton type="button" (click)="close()">Cancel</button>
        <button appButton="primary" type="submit" [disabled]="busy() || projects().length === 0">Create</button>
      </div>
    </form>
  `,
})
export class CreateTicket implements OnInit {
  /** This dialog, to close it (null when opened as a page). */
  protected readonly ref = inject<DialogRef<string>>(DialogRef, { optional: true });
  /** Start values when opened as a dialog: project, parent, status. */
  protected readonly data = inject<CreateTicketData | null>(DIALOG_DATA, { optional: true });
  /** Projects API client. */
  private readonly projectsApi = inject(ProjectsApi);
  /** Tickets API client. */
  private readonly api = inject(TicketsApi);
  /** Shows toast messages. */
  private readonly toasts = inject(Toasts);
  /** Router, for navigation. */
  private readonly router = inject(Router);
  /** Parent ticket when creating a sub-task. */
  protected readonly parent = this.data?.parent;
  /** Priority options. */
  protected readonly priorities = PRIORITIES;
  /** Severity options. */
  protected readonly severities = SEVERITIES;
  /** Projects the user may create tickets in. */
  protected readonly projects = signal<ProjectRow[]>([]);
  /** Statuses of the picked project. */
  protected readonly statuses = signal<Status[]>([]);
  /** Project members (for assignee and @mentions). */
  protected readonly people = signal<Person[]>([]);
  /** Custom fields API client. */
  private readonly fieldsApi = inject(CustomFieldsApi);
  /** Live custom fields of the picked project. */
  protected readonly customFields = signal<CustomField[]>([]);
  /** Values typed into the custom fields. */
  protected readonly fieldValues = signal<FieldValues>({});
  /** True once the first load has finished. */
  protected readonly loaded = signal(false);
  /** True while a request is running (disables buttons). */
  protected readonly busy = signal(false);
  /** "Create another" ticked: keep the dialog open after saving. */
  protected readonly another = signal(false);
  /** Error text to show; null when none. */
  protected readonly error = signal<string | null>(null);
  /** Description HTML from the rich-text editor. */
  protected description = '';
  /** New ticket form. */
  protected readonly form = inject(FormBuilder).nonNullable.group({
    projectId: [''],
    type: ((this.data?.parent && !this.data.parent.epic ? 'SubTask' : 'Story') as TicketType),
    title: [''],
    statusId: [''],
    assigneeUserId: [''],
    priority: ['Medium' as Priority],
    points: [null as number | null],
    hours: [null as number | null],
    dueDate: [''],
    labels: [[] as string[]],
    steps: [''],
    expected: [''],
    actual: [''],
    environment: [''],
    severity: ['Major' as Severity],
  });
  /** Live form values as a signal. */
  protected readonly v = toSignal(this.form.valueChanges, { initialValue: this.form.getRawValue() });
  /** What the assignee suggestions look at; the same value while nothing in it changed. */
  protected readonly draft = computed<TicketDraft>(
    () => {
      const f = this.v();
      return { title: f.title ?? '', labels: (f.labels ?? []).join(), hours: f.hours ?? null, dueDate: f.dueDate ?? '' };
    },
    { equal: (a, b) => JSON.stringify(a) === JSON.stringify(b) },
  );
  /** Custom fields for the picked type. */
  protected readonly shownFields = computed(() => this.customFields().filter((f) => appliesTo(f, this.v().type ?? 'Task')));
  /** True when the chosen project lets the user upload files. */
  protected readonly canAttach = computed(() => this.projects().find((p) => p.id === this.v().projectId)?.permissions.includes('file.upload') ?? false);
  /** Files waiting for the new ticket. */
  private readonly files = viewChild(Attachments);
  /** Under an epic: story, task or bug. Under another parent: sub-task. No parent: anything but a sub-task. A parent can't be picked here. */
  protected readonly types = computed(() =>
    this.parent?.epic
      ? TYPES.filter((t) => t.value !== 'SubTask' && t.value !== 'Epic')
      : this.parent
        ? TYPES.filter((t) => t.value === 'SubTask')
        : TYPES.filter((t) => t.value !== 'SubTask'),
  );

  /** Loads projects the user may create tickets in and picks the start one. */
  async ngOnInit(): Promise<void> {
    const rows = (await this.projectsApi.list()).filter((p) => p.permissions.includes('ticket.create'));
    this.projects.set(rows);
    this.loaded.set(true);
    const start = this.data?.projectId && rows.some((p) => p.id === this.data!.projectId) ? this.data.projectId : rows[0]?.id;
    if (start) {
      this.form.controls.projectId.setValue(start);
      await this.loadProject();
    }
    if (this.parent) this.form.controls.projectId.disable();
  }

  /** Loads the picked project's statuses and members. */
  protected async loadProject(): Promise<void> {
    const id = this.form.controls.projectId.value;
    const [project, members] = await Promise.all([this.projectsApi.get(id), this.projectsApi.members(id)]);
    this.statuses.set(project.statuses);
    this.people.set(members.filter((m) => m.userId && !m.deactivated).map((m) => ({ userId: m.userId!, name: m.name })));
    this.form.controls.statusId.setValue(this.data?.statusId ?? project.statuses[0]?.id ?? '');
    this.form.controls.assigneeUserId.setValue('');
    this.fieldValues.set({});
    this.customFields.set((await this.fieldsApi.list(id).catch(() => ({ fields: [] as CustomField[] }))).fields.filter((x) => !x.deletedAt));
  }

  /**
   * Closes the dialog (or leaves the page) and opens the new ticket.
   * @param key The created ticket's key, if any.
   */
  protected close(key?: string): void {
    if (this.ref) this.ref.close(key);
    else void this.router.navigateByUrl(key ? `/app/tickets/${key}` : '/app/my-day');
  }

  /** Checks the form and creates the ticket. */
  protected async create(): Promise<void> {
    const f = this.form.getRawValue();
    if (!f.title.trim()) {
      this.error.set('Give the ticket a short title.');
      return;
    }
    const missing = missingRequired(this.customFields(), f.type, this.fieldValues());
    if (missing) {
      this.error.set(`${missing.name} is required.`);
      return;
    }
    this.busy.set(true);
    this.error.set(null);
    const bug = f.type === 'Bug';
    try {
      const { id, key } = await this.api.create(f.projectId, {
        type: f.type,
        title: f.title.trim(),
        description: this.description || null,
        statusId: f.statusId || null,
        assigneeUserId: f.assigneeUserId || null,
        priority: f.priority,
        points: f.points ?? null,
        hours: f.hours ?? null,
        dueDate: f.dueDate || null,
        labels: f.labels,
        parentId: this.parent?.id ?? null,
        fields: Object.fromEntries(Object.entries(this.fieldValues()).filter(([k]) => this.shownFields().some((x) => x.id === k))),
        ...(bug ? { steps: f.steps, expected: f.expected, actual: f.actual, environment: f.environment, severity: f.severity } : {}),
      });
      await this.files()?.uploadStaged(id);
      const board = this.api.board();
      const sprintId = board?.projectId === f.projectId && f.type !== 'Epic' && !this.parent ? board.sprintId : undefined;
      // Only Team Leads and Project Managers plan sprints; for others the ticket stays in the backlog.
      const planned = !sprintId || (await this.api.update(id, { sprintId }).then(() => true, () => false));
      this.toasts.show(planned ? `${key} created.` : `${key} created in the backlog. A Team Lead or Project Manager can add it to the sprint.`);
      this.api.created.update((n) => n + 1);
      if (this.another()) {
        this.form.patchValue({ title: '', steps: '', expected: '', actual: '' });
      } else {
        this.close(key);
      }
    } catch (e) {
      this.error.set(problem(e).title);
    } finally {
      this.busy.set(false);
    }
  }
}
