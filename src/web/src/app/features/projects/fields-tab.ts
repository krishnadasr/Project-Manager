import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { problem } from '../../core/api/api';
import { AskData, AskDialog } from '../../shared/ui/ask-dialog';
import { Badge } from '../../shared/ui/avatar-badge';
import { Button, Field } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { Overlays } from '../../shared/ui/overlays';
import { Toasts } from '../../shared/ui/toast';
import { CustomField, CustomFieldType, CustomFieldsApi, FIELD_TYPES } from '../tickets/custom-fields';
import { TicketType } from '../tickets/tickets.api';

/** Ticket types a field can apply to. */
const TYPES: { value: TicketType; label: string }[] = [
  { value: 'Story', label: 'Stories' },
  { value: 'Task', label: 'Tasks' },
  { value: 'Bug', label: 'Bugs' },
  { value: 'SubTask', label: 'Sub-tasks' },
];

/** An empty field form. */
const blank = (): Omit<CustomField, 'id'> & { id?: string } => ({ name: '', type: 'Text', required: false, appliesTo: [], options: [] });

/** Project settings → Fields (canvas CustomFields, FR-3.6/3.7). Free plan: 3 fields per project. */
@Component({
  selector: 'app-fields-tab',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Badge, Button, DatePipe, Field, Icon],
  styles: `
    table { width: 100%; border-collapse: collapse; }
    th, td { text-align: left; padding: 8px 6px; border-bottom: 1px solid var(--line); }
    th { font-weight: 600; font-size: 12px; color: var(--mut); }
    .types { display: flex; flex-wrap: wrap; gap: 4px 14px; }
    .types label { display: flex; align-items: center; gap: 6px; min-height: 44px; }
    .grid2 { display: grid; grid-template-columns: 1fr 1fr; gap: 12px; }
    @media (max-width: 640px) {
      .grid2 { grid-template-columns: 1fr; }
      thead { display: none; }
      tr { display: grid; grid-template-columns: minmax(0, 1fr) auto; padding: 8px 0; border-bottom: 1px solid var(--line); }
      td { border: 0; padding: 2px 0; }
    }
  `,
  template: `
    <section class="card stack" style="max-width:820px">
      <div class="row-wrap">
        <h2 class="grow">Custom fields</h2>
        @if (limit() !== null) {
          <span class="mut small">{{ live().length }} of {{ limit() }} on the Free plan</span>
        }
      </div>
      <table>
        <thead><tr><th>Field</th><th>Type</th><th>Used in</th><th><span class="sr-only">Actions</span></th></tr></thead>
        <tbody>
          @for (f of live(); track f.id) {
            <tr>
              <td><b>{{ f.name }}</b>@if (f.required) {&ngsp;<app-badge tone="watch">Required</app-badge> }</td>
              <td>{{ typeLabel(f.type) }}</td>
              <td>{{ usedIn(f) }}</td>
              <td style="text-align:right;white-space:nowrap">
                @if (canEdit()) {
                  <button appButton="icon" type="button" [attr.aria-label]="'Edit ' + f.name" (click)="edit(f)"><app-icon name="edit" [size]="16" /></button>
                  <button appButton="icon" type="button" [attr.aria-label]="'Delete ' + f.name" (click)="remove(f)"><app-icon name="trash" [size]="16" /></button>
                }
              </td>
            </tr>
          } @empty {
            <tr><td colspan="4" class="mut">No custom fields yet.</td></tr>
          }
        </tbody>
      </table>

      @if (canEdit()) {
        @if (full() && !draft().id) {
          <div class="alert" role="status">The Free plan has up to {{ limit() }} custom fields per project. Upgrade to Pro for unlimited fields.</div>
        } @else {
          <form class="stack" (submit)="$event.preventDefault(); save()">
            <h3 style="margin:0;font-size:14px">{{ draft().id ? 'Edit field' : 'New field' }}</h3>
            <div class="grid2">
              <label class="label">Name <input appField [value]="draft().name" maxlength="60" (input)="patch({ name: $any($event.target).value })" /></label>
              <label class="label">Type
                <select appField [disabled]="!!draft().id" (change)="patch({ type: $any($event.target).value })">
                  @for (t of fieldTypes; track t.value) {
                    <option [value]="t.value" [selected]="t.value === draft().type">{{ t.label }}</option>
                  }
                </select>
              </label>
            </div>
            @if (draft().type === 'SingleSelect' || draft().type === 'MultiSelect') {
              <label class="label">Options, one per line
                <textarea appField rows="3" [value]="draft().options.join('\\n')" (change)="patch({ options: lines($any($event.target).value) })"></textarea>
              </label>
            }
            <fieldset style="border:0;padding:0;margin:0">
              <legend class="small mut">Applies to (none ticked = all tickets)</legend>
              <div class="types">
                @for (t of ticketTypes; track t.value) {
                  <label><input type="checkbox" [checked]="draft().appliesTo.includes(t.value)" (change)="toggleType(t.value, $any($event.target).checked)" />{{ t.label }}</label>
                }
                <label><input type="checkbox" [checked]="draft().required" (change)="patch({ required: $any($event.target).checked })" />Required</label>
              </div>
            </fieldset>
            @if (error()) {
              <div class="alert" role="alert">{{ error() }}</div>
            }
            <div class="row-wrap">
              <button appButton="primary" type="submit" [disabled]="busy()">{{ draft().id ? 'Save field' : 'Add field' }}</button>
              @if (draft().id) {
                <button appButton type="button" (click)="draft.set(blankField())">Cancel</button>
              }
            </div>
          </form>
        }
      }

      @if (deleted().length) {
        <h3 style="margin:8px 0 0;font-size:14px">Deleted (restorable for 30 days)</h3>
        @for (f of deleted(); track f.id) {
          <div class="row-wrap">
            <span class="grow">{{ f.name }} <span class="mut small">deleted {{ f.deletedAt | date: 'd MMM' }}</span></span>
            @if (canEdit()) {
              <button appButton type="button" (click)="restore(f)">Restore</button>
            }
          </div>
        }
      }
    </section>
  `,
})
export class FieldsTab {
  /** The project. */
  readonly projectId = input.required<string>();
  /** True when the user may change fields (project.settings.edit). */
  readonly canEdit = input(false);
  /** Fields API client. */
  private readonly api = inject(CustomFieldsApi);
  /** Opens dialogs. */
  private readonly overlays = inject(Overlays);
  /** Shows toast messages. */
  private readonly toasts = inject(Toasts);
  protected readonly fieldTypes = FIELD_TYPES;
  protected readonly ticketTypes = TYPES;
  protected readonly blankField = blank;
  /** Every field, deleted ones included. */
  protected readonly fields = signal<CustomField[]>([]);
  /** Plan limit; null = unlimited. */
  protected readonly limit = signal<number | null>(null);
  /** The add/edit form. */
  protected readonly draft = signal(blank());
  /** True while saving. */
  protected readonly busy = signal(false);
  /** Error text to show; null when none. */
  protected readonly error = signal<string | null>(null);
  /** Live fields. */
  protected readonly live = computed(() => this.fields().filter((f) => !f.deletedAt));
  /** Deleted, still restorable. */
  protected readonly deleted = computed(() => this.fields().filter((f) => !!f.deletedAt));
  /** True when the plan's limit is reached. */
  protected readonly full = computed(() => this.limit() !== null && this.live().length >= this.limit()!);

  /** Loads when the project changes. */
  constructor() {
    effect(() => void this.load(this.projectId()));
  }

  /**
   * Loads the fields.
   * @param projectId The project.
   */
  private async load(projectId: string): Promise<void> {
    const r = await this.api.list(projectId);
    this.fields.set(r.fields);
    this.limit.set(r.limit);
  }

  /**
   * Label of a type.
   * @param t The type.
   */
  protected typeLabel(t: CustomFieldType): string {
    return FIELD_TYPES.find((x) => x.value === t)?.label ?? t;
  }

  /**
   * "All tickets" or "Bugs, Tasks".
   * @param f The field.
   */
  protected usedIn(f: CustomField): string {
    return f.appliesTo.length ? TYPES.filter((t) => f.appliesTo.includes(t.value)).map((t) => t.label).join(', ') : 'All tickets';
  }

  /**
   * Changes the form.
   * @param p The changed values.
   */
  protected patch(p: Partial<CustomField>): void {
    this.draft.update((d) => ({ ...d, ...p }));
  }

  /**
   * Ticks or unticks a ticket type.
   * @param t The type.
   * @param on True to tick.
   */
  protected toggleType(t: TicketType, on: boolean): void {
    this.draft.update((d) => ({ ...d, appliesTo: on ? [...d.appliesTo, t] : d.appliesTo.filter((x) => x !== t) }));
  }

  /**
   * Non-empty lines.
   * @param text Textarea text.
   */
  protected lines(text: string): string[] {
    return text.split('\n').map((l) => l.trim()).filter(Boolean);
  }

  /**
   * Puts a field in the form.
   * @param f The field.
   */
  protected edit(f: CustomField): void {
    this.error.set(null);
    this.draft.set({ ...f });
  }

  /** Adds or saves the field in the form. */
  protected async save(): Promise<void> {
    const d = this.draft();
    this.busy.set(true);
    this.error.set(null);
    try {
      if (d.id) await this.api.update(this.projectId(), d as CustomField);
      else await this.api.create(this.projectId(), d);
      this.draft.set(blank());
      await this.load(this.projectId());
    } catch (e) {
      this.error.set(problem(e).title);
    } finally {
      this.busy.set(false);
    }
  }

  /**
   * Asks, then deletes a field (values stay hidden for 30 days).
   * @param f The field.
   */
  protected remove(f: CustomField): void {
    const ask: AskData = {
      title: `Delete “${f.name}”?`,
      body: 'It disappears from every ticket. Its values are kept for 30 days, so you can restore it.',
      confirm: 'Delete field',
      danger: true,
    };
    this.overlays.openDialog<true, AskData, AskDialog>(AskDialog, ask, 'Delete field').closed.subscribe(async (yes) => {
      if (!yes) return;
      await this.api.remove(this.projectId(), f.id).catch((e) => this.toasts.show(problem(e).title));
      await this.load(this.projectId());
    });
  }

  /**
   * Restores a deleted field.
   * @param f The field.
   */
  protected async restore(f: CustomField): Promise<void> {
    await this.api.restore(this.projectId(), f.id).catch((e) => this.toasts.show(problem(e).title));
    await this.load(this.projectId());
  }
}
