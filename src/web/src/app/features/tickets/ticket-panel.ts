import { DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';
import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, viewChild } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { problem } from '../../core/api/api';
import { AuthService } from '../../core/auth/auth.service';
import { Avatar, Badge } from '../../shared/ui/avatar-badge';
import { Button, Field } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { Overlays } from '../../shared/ui/overlays';
import { Toasts } from '../../shared/ui/toast';
import { Attachments } from '../drive/attachments';
import { Attachment, DriveApi } from '../drive/drive.api';
import { CreateTicket, CreateTicketData } from './create-ticket';
import { CustomFieldInputs } from './custom-fields';
import { TimeLog } from '../time/time-log';
import { RichText } from './rich-text';
import { TicketComments } from './ticket-comments';
import { Activity, PRIORITIES, SEVERITIES, Ticket, TicketsApi, typeLabel } from './tickets.api';

/**
 * Canvas TicketPanel and Ticket (FR-4.2). Opens as a side panel (DIALOG_DATA.key) or as a full page (/tickets/:key).
 * Edits save field by field; the server decides who may change what.
 */
@Component({
  selector: 'app-ticket-panel',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, DatePipe, RichText, Avatar, Badge, Button, Field, Icon, TicketComments, Attachments, CustomFieldInputs, TimeLog],
  styles: `
    :host { display: block; }
    .page { max-width: 900px; padding: 20px; }
    .head { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
    .title { width: 100%; font-size: 20px; font-weight: 700; border-color: transparent; background: transparent; padding-left: 0; }
    .title:hover:not(:disabled), .title:focus { border-color: var(--line); background: var(--field); padding-left: 12px; }
    .grid { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 12px; }
    .bug { display: grid; gap: 12px; padding: 12px; border-radius: 12px; background: color-mix(in srgb, var(--block) 6%, transparent); }
    .rendered { line-height: 1.55; }
    .sub { display: flex; align-items: center; gap: 8px; padding: 6px 0; border-top: 1px solid var(--line); }
    .act { display: grid; grid-template-columns: 28px 1fr; gap: 8px; padding: 8px 0; border-top: 1px solid var(--line); font-size: 13px; }
    h3 { font-size: 14px; margin: 6px 0; }
    .blocker.on { padding: 12px; border-radius: 12px; background: color-mix(in srgb, var(--block) 8%, transparent); }
    .qa { padding: 12px; border-radius: 12px; background: var(--sub); }
    @media (max-width: 640px) { .grid { grid-template-columns: 1fr; } .page { padding: 12px; } }
  `,
  template: `
    <div class="stack" [class.page]="!ref" [class.box]="!ref" (paste)="files()?.pasted($event)">
      @if (ticket(); as t) {
        <div class="head">
          @if (t.parent) {
            <a class="mut small" [routerLink]="['/app/tickets', t.parent.key]" (click)="ref?.close()">{{ t.parent.key }} /</a>
          }
          <span class="mut num">{{ t.key }} · {{ typeLabel(t.type) }}</span>
          <span class="grow"></span>
          @if (ref) {
            <a appButton [routerLink]="['/app/tickets', t.key]" (click)="ref.close()"><app-icon name="expand" [size]="16" />Open full page</a>
            <button appButton="icon" type="button" aria-label="Close panel" (click)="ref.close()"><app-icon name="close" /></button>
          } @else {
            <a appButton [routerLink]="['/app/projects', t.projectId]">{{ t.projectName }}</a>
          }
        </div>
        @if (t.isArchived) {
          <div class="notice">This project is archived; the ticket is read-only.</div>
        }
        <input appField class="title" aria-label="Title" [value]="t.title" [disabled]="!canEdit()" (change)="save({ title: $any($event.target).value })" maxlength="200" />

        <div class="grid">
          <label class="label"
            >Status
            <select appField [disabled]="!canMove()" (change)="save({ statusId: $any($event.target).value })">
              @for (s of t.statuses; track s.id) {
                <option [value]="s.id" [selected]="s.id === t.statusId">{{ s.name }}</option>
              }
            </select>
          </label>
          <label class="label"
            >Assignee
            <select appField [disabled]="!canAssign()" (change)="save({ assigneeUserId: $any($event.target).value || null })">
              <option value="" [selected]="!t.assigneeUserId">Unassigned</option>
              @for (p of assignable(); track p.userId) {
                <option [value]="p.userId" [selected]="p.userId === t.assigneeUserId">{{ p.name }}</option>
              }
            </select>
          </label>
          <label class="label"
            >Priority
            <select appField [disabled]="!canEdit()" (change)="save({ priority: $any($event.target).value })">
              @for (p of priorities; track p) {
                <option [value]="p" [selected]="p === t.priority">{{ p }}</option>
              }
            </select>
          </label>
          <label class="label">Due date <input appField type="date" [value]="t.dueDate ?? ''" [disabled]="!canEdit()" (change)="save({ dueDate: $any($event.target).value || null })" /></label>
          <label class="label">Points <input appField type="number" min="0" step="0.5" [value]="t.points ?? ''" [disabled]="!canEdit()" (change)="save({ points: num($event) })" /></label>
          <label class="label">Hours <input appField type="number" min="0" step="0.25" [value]="t.hours ?? ''" [disabled]="!canEdit()" (change)="save({ hours: num($event) })" /></label>
        </div>
        <label class="label"
          >Labels
          <input appField [value]="t.labels.join(', ')" [disabled]="!canEdit()" placeholder="payments, ios" (change)="save({ labels: splitLabels($event) })" />
        </label>
        @if (t.customFields.length) {
          <app-custom-field-inputs [fields]="t.customFields" [values]="t.fields ?? {}" [people]="t.people" [disabled]="!canEdit()" (changed)="save({ fields: $event })" />
        }

        <div class="label">
          Description
          @if (canEdit()) {
            <app-rich-text [value]="t.description" placeholder="Add details, acceptance criteria" (committed)="saveDescription($event)" />
          } @else if (t.description) {
            <div class="rendered" [innerHTML]="t.description"></div>
          } @else {
            <span class="mut">No description.</span>
          }
        </div>

        @if (t.type === 'Bug') {
          <div class="bug">
            <label class="label">Steps to reproduce <textarea appField rows="3" [value]="t.steps ?? ''" [disabled]="!canEdit()" (change)="save({ steps: $any($event.target).value })"></textarea></label>
            <div class="grid">
              <label class="label">Expected <textarea appField rows="2" [value]="t.expected ?? ''" [disabled]="!canEdit()" (change)="save({ expected: $any($event.target).value })"></textarea></label>
              <label class="label">Actual <textarea appField rows="2" [value]="t.actual ?? ''" [disabled]="!canEdit()" (change)="save({ actual: $any($event.target).value })"></textarea></label>
              <label class="label">Environment <input appField [value]="t.environment ?? ''" [disabled]="!canEdit()" (change)="save({ environment: $any($event.target).value })" /></label>
              <label class="label"
                >Severity
                <select appField [disabled]="!canEdit()" (change)="save({ severity: $any($event.target).value || null })">
                  <option value="">—</option>
                  @for (s of severities; track s) {
                    <option [value]="s" [selected]="s === t.severity">{{ s }}</option>
                  }
                </select>
              </label>
            </div>
          </div>
        }

        <section class="blocker" [class.on]="!!t.blockedReason" aria-label="Blocked">
          @if (t.blockedReason) {
            <div class="row-wrap">
              <app-badge tone="block">Blocked {{ blockedDays(t) }}d</app-badge>
              <span class="grow">{{ t.blockedReason }}</span>
              @if (canEdit()) {
                <button appButton="flat" type="button" (click)="save({ blockedReason: null })">Unblock</button>
              }
            </div>
            @if (t.blockedBy) {
              <div class="small">Blocked by <a [routerLink]="['/app/tickets', t.blockedBy.key]" (click)="ref?.close()">{{ t.blockedBy.key }} {{ t.blockedBy.title }}</a></div>
            }
          } @else if (canEdit()) {
            @if (blocking()) {
              <div class="grid">
                <label class="label">Why is it blocked?<input appField #reason (input)="0" maxlength="500" placeholder="Waiting for the client's API keys" /></label>
                <label class="label">Blocked by ticket (optional)<input appField #byKey maxlength="30" placeholder="PAY-12" /></label>
              </div>
              <div class="row-wrap">
                <button appButton="primary" type="button" [disabled]="!reason.value.trim()" (click)="block(reason.value, byKey.value)">Mark blocked</button>
                <button appButton="flat" type="button" (click)="blocking.set(false)">Cancel</button>
              </div>
            } @else {
              <div><button appButton="flat" type="button" (click)="blocking.set(true)"><app-icon name="flag" [size]="16" />Mark blocked</button></div>
            }
          }
        </section>

        @if (canQa() && statusName(t.statusId).toLowerCase() === 'ready for qa') {
          <section class="qa" aria-label="QA result">
            <h3>QA result</h3>
            <div class="row-wrap">
              <button appButton="primary" type="button" (click)="qa(t, 'Pass')"><app-icon name="check" [size]="16" />Pass</button>
              <input appField #failNote (input)="0" class="grow" aria-label="What failed" maxlength="1000" placeholder="What failed? (needed to fail)" />
              <button appButton="danger" type="button" [disabled]="!failNote.value.trim()" (click)="qa(t, 'Fail', failNote.value)">Fail</button>
            </div>
            <div class="mut small">Pass moves it to Done; Fail sends it back to In progress with your note.</div>
          </section>
        }

        @if (t.type !== 'SubTask') {
          <section>
            <div class="row-wrap">
              <h3 class="grow">Sub-tasks ({{ t.subTasks.length }})</h3>
              @if (t.permissions.includes('ticket.create')) {
                <button appButton="flat" type="button" (click)="addSubTask(t)"><app-icon name="plus" [size]="16" />Add sub-task</button>
              }
            </div>
            @for (s of t.subTasks; track s.id) {
              <div class="sub">
                <a class="num" [routerLink]="['/app/tickets', s.key]" (click)="ref?.close()">{{ s.key }}</a>
                <span class="grow">{{ s.title }}</span>
                <app-badge [tone]="statusTone(s.statusId)">{{ statusName(s.statusId) }}</app-badge>
              </div>
            } @empty {
              <div class="mut small">No sub-tasks.</div>
            }
          </section>
        }

        <section aria-label="Attachments">
          <h3>Attachments ({{ ticketFiles().length }})</h3>
          <app-attachments
            [projectId]="t.projectId"
            [ticketId]="t.id"
            [files]="ticketFiles()"
            [canAdd]="canAttach()"
            [canRemove]="canEdit()"
            (changed)="loadFiles(t)"
          />
        </section>

        <section aria-label="Time">
          <app-time-log [ticketId]="t.id" />
        </section>

        <app-ticket-comments
          [ticketId]="t.id"
          [projectId]="t.projectId"
          [people]="t.people"
          [canComment]="canEdit()"
          [canAttach]="canAttach()"
          [attachments]="attachments()"
          (filesChanged)="loadFiles(t)"
        />

        <section aria-label="Activity">
          <h3>Activity</h3>
          @for (a of activity(); track a.id) {
            <div class="act">
              <app-avatar [name]="a.actorName" [size]="24" />
              <div>
                <b>{{ a.actorName }}</b>
                @if (a.kind === 'Created') {
                  created this ticket
                } @else {
                  @for (c of a.changes; track $index; let last = $last) {
                    changed {{ c.field }}@if (c.to !== 'edited') { from <b>{{ c.from ?? 'none' }}</b> to <b>{{ c.to ?? 'none' }}</b>}{{ last ? '' : ';' }}
                  }
                }
                <div class="mut small">{{ a.at | date: 'd MMM, HH:mm' }}</div>
              </div>
            </div>
          } @empty {
            <div class="mut small">No activity yet.</div>
          }
        </section>
      } @else if (error()) {
        <div class="alert" role="alert">{{ error() }}</div>
        @if (ref) {
          <button appButton type="button" (click)="ref.close()">Close</button>
        }
      } @else {
        <div class="mut">Loading ticket…</div>
      }
    </div>
  `,
})
export class TicketPanel {
  /** Route param when opened as a full page. */
  readonly key = input<string>();
  /** This dialog, to close it (null when opened as a page). */
  protected readonly ref = inject<DialogRef<boolean>>(DialogRef, { optional: true });
  /** Ticket key when opened as a side panel. */
  private readonly data = inject<{ key: string } | null>(DIALOG_DATA, { optional: true });
  /** Tickets API client. */
  private readonly api = inject(TicketsApi);
  /** Signed-in user and auth calls. */
  private readonly auth = inject(AuthService);
  /** Shows toast messages. */
  private readonly toasts = inject(Toasts);
  /** Opens dialogs and side panels. */
  private readonly overlays = inject(Overlays);
  /** Router, for navigation. */
  private readonly router = inject(Router);
  /** Priority options. */
  protected readonly priorities = PRIORITIES;
  /** Severity options. */
  protected readonly severities = SEVERITIES;
  /** Ticket type → display label, for the template. */
  protected readonly typeLabel = typeLabel;
  /** The loaded ticket; null while loading. */
  protected readonly ticket = signal<Ticket | null>(null);
  /** Every file on the ticket and its comments. */
  protected readonly attachments = signal<Attachment[]>([]);
  /** Files on the ticket itself (not on a comment). */
  protected readonly ticketFiles = computed(() => this.attachments().filter((a) => !a.commentId));
  /** The ticket's attachment box (paste target). */
  protected readonly files = viewChild(Attachments);
  /** Drive API client. */
  private readonly drive = inject(DriveApi);
  /** Ticket history, newest first. */
  protected readonly activity = signal<Activity[]>([]);
  /** Error text to show; null when none. */
  protected readonly error = signal<string | null>(null);

  /** True when the user has this permission on the ticket's project. */
  private readonly can = (p: string) => this.ticket()?.permissions.includes(p) ?? false;
  /** True when the ticket is assigned to the user. */
  private readonly mine = computed(() => this.ticket()?.assigneeUserId === this.auth.me()?.userId);
  /** True when the user may edit fields. */
  protected readonly canEdit = computed(() => this.can('ticket.edit'));
  /** True when the user may attach files (ticket edit + file upload). */
  protected readonly canAttach = computed(() => this.canEdit() && this.can('file.upload'));
  /** True when the user may change the status. */
  protected readonly canMove = computed(() => this.canEdit() && (this.can('ticket.transition.any') || (this.mine() && this.can('ticket.transition.own'))));
  /** True when the user may pass or fail QA. */
  protected readonly canQa = computed(() => this.can('ticket.qa'));
  /** True while the "mark blocked" form is open. */
  protected readonly blocking = signal(false);
  /** True when the user may change the assignee. */
  protected readonly canAssign = computed(() => this.canEdit() && (this.can('ticket.assign.any') || this.can('ticket.assign.self')));
  /** Without assign.any you can only pick yourself (or keep the current assignee shown). */
  protected readonly assignable = computed(() => {
    const t = this.ticket();
    if (!t) return [];
    return this.can('ticket.assign.any') ? t.people : t.people.filter((p) => p.userId === this.auth.me()?.userId || p.userId === t.assigneeUserId);
  });

  /** Loads the ticket whenever its key changes. */
  constructor() {
    effect(() => {
      const key = this.data?.key ?? this.key();
      if (key) void this.load(key);
    });
  }

  /**
   * A status name, or "—".
   * @param id Status id.
   */
  protected statusName(id: string): string {
    return this.ticket()?.statuses.find((s) => s.id === id)?.name ?? '—';
  }

  /**
   * Badge tone for a status.
   * @param id Status id.
   */
  protected statusTone(id: string): 'ok' | 'watch' | undefined {
    const c = this.ticket()?.statuses.find((s) => s.id === id)?.category;
    return c === 'Done' ? 'ok' : c === 'InProgress' ? 'watch' : undefined;
  }

  /**
   * Whole days since the ticket was blocked.
   * @param t The ticket.
   */
  protected blockedDays(t: Ticket): number {
    return t.blockedAt ? Math.max(0, Math.floor((Date.now() - Date.parse(t.blockedAt)) / 86_400_000)) : 0;
  }

  /**
   * Marks the ticket blocked.
   * @param reason Why it is blocked.
   * @param byKey Key of the blocking ticket (optional).
   */
  protected async block(reason: string, byKey: string): Promise<void> {
    await this.save({ blockedReason: reason.trim(), blockedByKey: byKey.trim() || null });
    this.blocking.set(!this.ticket()?.blockedReason); // stays open if the server refused
  }

  /**
   * Records QA pass or fail.
   * @param t The ticket.
   * @param result Pass or Fail.
   * @param note Why it failed.
   */
  protected async qa(t: Ticket, result: 'Pass' | 'Fail', note?: string): Promise<void> {
    try {
      await this.api.qa(t.id, result, note?.trim());
      this.toasts.show(result === 'Pass' ? `${t.key} passed QA.` : `${t.key} sent back to In progress.`);
      await this.load(t.key);
      setTimeout(() => void this.api.activity(t.id).then((a) => this.activity.set(a)), 2500);
    } catch (e) {
      this.toasts.show(problem(e).title);
    }
  }

  /**
   * Number from an input, or null when empty.
   * @param e The input event.
   */
  protected num(e: Event): number | null {
    const v = (e.target as HTMLInputElement).value;
    return v === '' ? null : +v;
  }

  /**
   * Comma-separated input to labels.
   * @param e The input event.
   */
  protected splitLabels(e: Event): string[] {
    return (e.target as HTMLInputElement).value.split(',').map((l) => l.trim()).filter(Boolean);
  }

  /**
   * Saves the description if it changed.
   * @param html Editor HTML.
   */
  protected saveDescription(html: string): Promise<void> | void {
    if ((html || null) !== (this.ticket()?.description ?? null)) return this.save({ description: html || null });
  }

  /**
   * Saves fields, reloads, and refreshes the history a moment later.
   * @param changes Fields to change.
   */
  protected async save(changes: object): Promise<void> {
    const t = this.ticket()!;
    try {
      await this.api.update(t.id, changes);
      await this.load(t.key);
      // The activity entry is written by the outbox worker a moment later.
      setTimeout(() => void this.api.activity(t.id).then((a) => this.activity.set(a)), 2500);
    } catch (e) {
      this.toasts.show(problem(e).title);
      await this.load(t.key); // put the old value back on screen
    }
  }

  /**
   * Opens New sub-task under this ticket.
   * @param t The ticket.
   */
  protected addSubTask(t: Ticket): void {
    this.overlays
      .openDialog<string, CreateTicketData, CreateTicket>(CreateTicket, { projectId: t.projectId, parent: { id: t.id, key: t.key } }, 'New sub-task')
      .closed.subscribe(() => void this.load(t.key));
  }

  /**
   * Reloads the ticket's files (after an upload or removal).
   * @param t The ticket.
   */
  protected async loadFiles(t: Ticket): Promise<void> {
    try {
      this.attachments.set(await this.drive.attachments(t.projectId, t.id));
    } catch {
      this.attachments.set([]);
    }
  }

  /**
   * Loads the ticket and its history.
   * @param key The ticket key.
   */
  private async load(key: string): Promise<void> {
    try {
      const t = await this.api.get(key);
      this.ticket.set(t);
      this.activity.set(await this.api.activity(t.id));
      await this.loadFiles(t);
      if (!this.ref && t.key !== key) await this.router.navigate(['/app/tickets', t.key], { replaceUrl: true }); // old key → current key
    } catch (e) {
      this.error.set(problem(e).status === 404 ? 'This ticket doesn’t exist or you don’t have access.' : problem(e).title);
    }
  }
}
