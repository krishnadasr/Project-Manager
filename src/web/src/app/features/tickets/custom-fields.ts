import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, Injectable, inject, input, output } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { Field } from '../../shared/ui/button';
import type { Person, TicketType } from './tickets.api';

export type CustomFieldType = 'Text' | 'Number' | 'Date' | 'SingleSelect' | 'MultiSelect' | 'User' | 'Checkbox';
export type FieldValue = string | number | boolean | string[] | null;
/** Field id → value, as stored on a ticket. */
export type FieldValues = Record<string, FieldValue>;

export interface CustomField {
  id: string;
  name: string;
  type: CustomFieldType;
  required: boolean;
  /** Ticket types; empty = all. */
  appliesTo: TicketType[];
  options: string[];
  /** Set when deleted (restorable for 30 days). */
  deletedAt?: string | null;
}

/** Type choices with labels (Fields tab). */
export const FIELD_TYPES: { value: CustomFieldType; label: string }[] = [
  { value: 'Text', label: 'Text' },
  { value: 'Number', label: 'Number' },
  { value: 'Date', label: 'Date' },
  { value: 'SingleSelect', label: 'Dropdown (one)' },
  { value: 'MultiSelect', label: 'Dropdown (many)' },
  { value: 'User', label: 'Person' },
  { value: 'Checkbox', label: 'Checkbox' },
];

/**
 * True when the field shows on tickets of this type.
 * @param f The field.
 * @param type The ticket type.
 */
export function appliesTo(f: CustomField, type: TicketType): boolean {
  return f.appliesTo.length === 0 || f.appliesTo.includes(type);
}

/**
 * True for null, '', [] and false (same rule as the server's CustomFieldRules.IsEmpty).
 * @param v The value.
 */
export function isEmpty(v: FieldValue | undefined): boolean {
  return v === null || v === undefined || v === '' || v === false || (Array.isArray(v) && v.length === 0);
}

/**
 * First required field that applies to the type and has no value; null when all are filled.
 * @param fields The project's fields.
 * @param type The ticket type.
 * @param values The values.
 */
export function missingRequired(fields: CustomField[], type: TicketType, values: FieldValues): CustomField | null {
  return fields.find((f) => f.required && appliesTo(f, type) && isEmpty(values[f.id])) ?? null;
}

/**
 * A value as text (board filters, read-only view).
 * @param f The field.
 * @param v The value.
 * @param people Project members, for person fields.
 */
export function showValue(f: CustomField, v: FieldValue | undefined, people: Person[] = []): string {
  if (isEmpty(v) && v !== false) return '—';
  if (f.type === 'Checkbox') return v ? 'Yes' : 'No';
  if (f.type === 'User') return people.find((p) => p.userId === v)?.name ?? 'Former member';
  return Array.isArray(v) ? v.join(', ') : String(v);
}

/** One board/list filter choice: "Environment: Production". value = "fieldId|option". */
export interface FieldFilter {
  value: string;
  label: string;
}

/**
 * Filter choices for the board and list: each option of select fields, Yes/No of checkboxes, each member for person fields.
 * @param fields The project's live fields.
 * @param people Project members.
 */
export function fieldFilters(fields: CustomField[], people: Person[]): FieldFilter[] {
  return fields.flatMap((f) => {
    const opts =
      f.type === 'SingleSelect' || f.type === 'MultiSelect' ? f.options.map((o) => [o, o])
      : f.type === 'Checkbox' ? [['true', 'Yes'], ['false', 'No']]
      : f.type === 'User' ? people.map((p) => [p.userId, p.name])
      : [];
    return opts.map(([v, l]) => ({ value: `${f.id}|${v}`, label: `${f.name}: ${l}` }));
  });
}

/**
 * True when a ticket's values pass a filter choice ('' = no filter).
 * @param values The ticket's field values.
 * @param filter "fieldId|option" from fieldFilters.
 */
export function matchesFilter(values: FieldValues | null | undefined, filter: string): boolean {
  if (!filter) return true;
  const [id, want] = [filter.slice(0, filter.indexOf('|')), filter.slice(filter.indexOf('|') + 1)];
  const v = values?.[id];
  if (want === 'false') return v === false || v === undefined || v === null;
  if (want === 'true') return v === true;
  return Array.isArray(v) ? v.includes(want) : v === want;
}

/** Fields tab API (FR-3.6). */
@Injectable({ providedIn: 'root' })
export class CustomFieldsApi {
  /** HTTP client for API calls. */
  private readonly http = inject(HttpClient);

  /**
   * Live fields and those deleted in the last 30 days, plus the plan's limit (null = none).
   * @param projectId The project.
   */
  list(projectId: string): Promise<{ limit: number | null; fields: CustomField[] }> {
    return firstValueFrom(this.http.get<{ limit: number | null; fields: CustomField[] }>(`/api/projects/${projectId}/fields`));
  }

  /**
   * Adds a field (402 when the Free plan has 3).
   * @param projectId The project.
   * @param f The field.
   */
  create(projectId: string, f: Omit<CustomField, 'id'>): Promise<{ id: string }> {
    return firstValueFrom(this.http.post<{ id: string }>(`/api/projects/${projectId}/fields`, f));
  }

  /**
   * Saves name, required, types and options.
   * @param projectId The project.
   * @param f The field.
   */
  update(projectId: string, f: CustomField): Promise<void> {
    return firstValueFrom(this.http.put<void>(`/api/projects/${projectId}/fields/${f.id}`, f));
  }

  /**
   * Hides a field; values stay for a restore.
   * @param projectId The project.
   * @param id The field.
   */
  remove(projectId: string, id: string): Promise<void> {
    return firstValueFrom(this.http.delete<void>(`/api/projects/${projectId}/fields/${id}`));
  }

  /**
   * Brings a deleted field back.
   * @param projectId The project.
   * @param id The field.
   */
  restore(projectId: string, id: string): Promise<void> {
    return firstValueFrom(this.http.post<void>(`/api/projects/${projectId}/fields/${id}/restore`, {}));
  }
}

/** Inputs for a ticket's custom fields (panel, full page, Create ticket). Emits each change; the parent saves. */
@Component({
  selector: 'app-custom-field-inputs',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Field],
  styles: `
    :host { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 12px; }
    .check { display: flex; align-items: center; gap: 8px; min-height: 44px; }
    .multi { display: flex; flex-wrap: wrap; gap: 4px 12px; }
    @media (max-width: 640px) { :host { grid-template-columns: minmax(0, 1fr); } }
  `,
  template: `
    @for (f of fields(); track f.id) {
      @let v = values()[f.id];
      @switch (f.type) {
        @case ('Checkbox') {
          <label class="check"><input type="checkbox" [checked]="v === true" [disabled]="disabled()" (change)="set(f, $any($event.target).checked)" />{{ f.name }}{{ f.required ? ' *' : '' }}</label>
        }
        @case ('MultiSelect') {
          <fieldset class="label" style="border:0;padding:0;margin:0">
            <legend>{{ f.name }}{{ f.required ? ' *' : '' }}</legend>
            <div class="multi">
              @for (o of f.options; track o) {
                <label class="check"><input type="checkbox" [checked]="picked(v, o)" [disabled]="disabled()" (change)="toggle(f, v, o, $any($event.target).checked)" />{{ o }}</label>
              }
            </div>
          </fieldset>
        }
        @case ('SingleSelect') {
          <label class="label">{{ f.name }}{{ f.required ? ' *' : '' }}
            <select appField [disabled]="disabled()" (change)="set(f, $any($event.target).value || null)">
              <option value="">—</option>
              @for (o of f.options; track o) {
                <option [value]="o" [selected]="o === v">{{ o }}</option>
              }
            </select>
          </label>
        }
        @case ('User') {
          <label class="label">{{ f.name }}{{ f.required ? ' *' : '' }}
            <select appField [disabled]="disabled()" (change)="set(f, $any($event.target).value || null)">
              <option value="">—</option>
              @for (p of people(); track p.userId) {
                <option [value]="p.userId" [selected]="p.userId === v">{{ p.name }}</option>
              }
            </select>
          </label>
        }
        @case ('Number') {
          <label class="label">{{ f.name }}{{ f.required ? ' *' : '' }}
            <input appField type="number" [value]="v ?? ''" [disabled]="disabled()" (change)="setNumber(f, $any($event.target).value)" />
          </label>
        }
        @case ('Date') {
          <label class="label">{{ f.name }}{{ f.required ? ' *' : '' }}
            <input appField type="date" [value]="v ?? ''" [disabled]="disabled()" (change)="set(f, $any($event.target).value || null)" />
          </label>
        }
        @default {
          <label class="label">{{ f.name }}{{ f.required ? ' *' : '' }}
            <input appField [value]="v ?? ''" maxlength="500" [disabled]="disabled()" (change)="set(f, $any($event.target).value.trim() || null)" />
          </label>
        }
      }
    }
  `,
})
export class CustomFieldInputs {
  /** Fields that apply to the ticket, in order. */
  readonly fields = input.required<CustomField[]>();
  /** Current values. */
  readonly values = input<FieldValues>({});
  /** Project members, for person fields. */
  readonly people = input<Person[]>([]);
  /** Read-only. */
  readonly disabled = input(false);
  /** One field changed: { [id]: value }. */
  readonly changed = output<FieldValues>();

  /**
   * Emits one value.
   * @param f The field.
   * @param v The new value.
   */
  protected set(f: CustomField, v: FieldValue): void {
    this.changed.emit({ [f.id]: v });
  }

  /**
   * Emits a number (empty clears).
   * @param f The field.
   * @param raw The input's text.
   */
  protected setNumber(f: CustomField, raw: string): void {
    this.set(f, raw === '' ? null : Number(raw));
  }

  /**
   * True when a multi-select value holds the option.
   * @param v The value.
   * @param o The option.
   */
  protected picked(v: FieldValue | undefined, o: string): boolean {
    return Array.isArray(v) && v.includes(o);
  }

  /**
   * Adds or removes one option of a multi-select.
   * @param f The field.
   * @param v The current value.
   * @param o The option.
   * @param on True to add.
   */
  protected toggle(f: CustomField, v: FieldValue | undefined, o: string, on: boolean): void {
    const list = Array.isArray(v) ? v.filter((x) => x !== o) : [];
    this.set(f, on ? [...list, o] : list);
  }
}
