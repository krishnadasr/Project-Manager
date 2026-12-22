import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { problem } from '../../core/api/api';
import { Badge } from '../../shared/ui/avatar-badge';
import { Button, Field } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { Toasts } from '../../shared/ui/toast';
import { TEMPLATES } from '../projects/create-project';
import { CATEGORIES, Category, Template } from '../projects/projects.api';
import { AdminApi, WorkflowTemplate } from './admin.api';

/** Admin console > Workflow templates: the statuses new projects start with (FR-3.5). */
@Component({
  selector: 'app-workflows',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Badge, Button, Field, Icon],
  styles: `
    section { padding: 16px; margin-top: 12px; display: grid; gap: 8px; }
    .s { display: grid; grid-template-columns: minmax(0, 1fr) 150px 36px 36px 36px; gap: 8px; align-items: center; }
    .seg { flex-wrap: wrap; width: max-content; max-width: 100%; }
    @media (max-width: 600px) { .s { grid-template-columns: minmax(0, 1fr) 36px 36px 36px; } .s select { grid-column: 1 / -1; grid-row: 2; } .s { padding-bottom: 8px; border-bottom: 1px solid var(--line); } }
  `,
  template: `
    <div class="page-head"><h1>Workflow templates</h1></div>
    <p class="mut">The statuses a new project starts with. Projects you already have don’t change.</p>
    <div class="seg glass" role="tablist" aria-label="Template">
      @for (t of all(); track t.template) {
        <button type="button" role="tab" [attr.aria-selected]="t.template === picked()" (click)="pick(t.template)">{{ label(t.template) }}</button>
      }
    </div>
    @if (all().length) {
      <section class="box" aria-label="Statuses">
        <div>@if (current()?.custom) {<app-badge tone="watch">Your own</app-badge>} @else {<app-badge>Built in</app-badge>}</div>
        @for (s of rows(); track $index; let i = $index) {
          <div class="s">
            <input appField maxlength="40" [value]="s.name" [attr.aria-label]="'Status ' + (i + 1) + ' name'" (input)="edit(i, { name: $any($event.target).value })" />
            <select appField [attr.aria-label]="'Category of ' + (s.name || 'status ' + (i + 1))" (change)="edit(i, { category: $any($event.target).value })">
              @for (c of categories; track c.value) {
                <option [value]="c.value" [selected]="c.value === s.category">{{ c.label }}</option>
              }
            </select>
            <button appButton="icon" type="button" [attr.aria-label]="'Move ' + s.name + ' up'" [disabled]="i === 0" (click)="up(i)"><app-icon name="chevronUp" [size]="16" /></button>
            <button appButton="icon" type="button" [attr.aria-label]="'Move ' + s.name + ' down'" [disabled]="i === rows().length - 1" (click)="up(i + 1)"><app-icon name="chevronDown" [size]="16" /></button>
            <button appButton="icon" type="button" [attr.aria-label]="'Remove ' + s.name" (click)="remove(i)"><app-icon name="close" [size]="16" /></button>
          </div>
        }
        <div><button appButton type="button" (click)="add()"><app-icon name="plus" [size]="16" />Add status</button></div>
        @if (error()) {
          <div class="alert" role="alert">{{ error() }}</div>
        }
        <div class="row-wrap">
          <button appButton="primary" type="button" [disabled]="busy()" (click)="save(rows())">Save template</button>
          @if (current()?.custom) {
            <button appButton type="button" [disabled]="busy()" (click)="save([])">Back to built in</button>
          }
        </div>
      </section>
    } @else if (error()) {
      <div class="alert" role="alert">{{ error() }}</div>
    } @else {
      <div class="mut">Loading…</div>
    }
  `,
})
export class Workflows {
  /** Admin API client. */
  private readonly api = inject(AdminApi);
  /** Shows toast messages. */
  private readonly toasts = inject(Toasts);
  /** Status categories. */
  protected readonly categories = CATEGORIES;
  /** Every template. */
  protected readonly all = signal<WorkflowTemplate[]>([]);
  /** The template shown. */
  protected readonly picked = signal<Template>('Scrum');
  /** Statuses being edited. */
  protected readonly rows = signal<{ name: string; category: Category }[]>([]);
  /** The saved template. */
  protected readonly current = computed(() => this.all().find((t) => t.template === this.picked()));
  /** True while saving. */
  protected readonly busy = signal(false);
  /** Error text to show; null when none. */
  protected readonly error = signal<string | null>(null);

  /** Reads the templates. */
  constructor() {
    void this.load();
  }

  /**
   * Template name as the create page shows it.
   * @param t The template.
   */
  protected label(t: Template): string {
    return TEMPLATES.find((x) => x.value === t)?.name ?? t;
  }

  /**
   * Shows a template.
   * @param t The template.
   */
  protected pick(t: Template): void {
    this.picked.set(t);
    this.rows.set(this.current()?.statuses ?? []);
    this.error.set(null);
  }

  /**
   * Changes one status.
   * @param i Its place.
   * @param change The changed fields.
   */
  protected edit(i: number, change: Partial<{ name: string; category: Category }>): void {
    this.rows.update((l) => l.map((s, j) => (j === i ? { ...s, ...change } : s)));
  }

  /**
   * Swaps a status with the one above.
   * @param i Its place.
   */
  protected up(i: number): void {
    this.rows.update((l) => l.map((s, j) => (j === i ? l[i - 1] : j === i - 1 ? l[i] : s)));
  }

  /**
   * Takes a status out.
   * @param i Its place.
   */
  protected remove(i: number): void {
    this.rows.update((l) => l.filter((_, j) => j !== i));
  }

  /** Adds a status at the end. */
  protected add(): void {
    this.rows.update((l) => [...l, { name: '', category: 'InProgress' }]);
  }

  /**
   * Saves the template.
   * @param statuses The statuses; none = built in.
   */
  protected async save(statuses: { name: string; category: Category }[]): Promise<void> {
    if (!statuses.length && !this.current()?.custom) {
      this.error.set('Keep at least a To do and a Done status.');
      return;
    }
    this.busy.set(true);
    this.error.set(null);
    try {
      await this.api.saveWorkflow(this.picked(), statuses);
      this.toasts.show('Template saved.');
      await this.load();
    } catch (e) {
      this.error.set(problem(e).title);
    } finally {
      this.busy.set(false);
    }
  }

  /** Reads the templates and shows the picked one. */
  private async load(): Promise<void> {
    try {
      this.all.set(await this.api.workflows());
      this.pick(this.picked());
    } catch (e) {
      this.error.set(problem(e).title);
    }
  }
}
