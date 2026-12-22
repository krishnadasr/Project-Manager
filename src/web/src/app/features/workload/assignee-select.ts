import { ChangeDetectionStrategy, Component, computed, effect, inject, input, output, signal } from '@angular/core';
import { Field } from '../../shared/ui/button';
import { Person } from '../tickets/tickets.api';
import { AssigneeOption, TicketDraft, WorkloadApi } from './workload.api';

/** Assignee list with up to three suggestions on top and a capacity warning below. The warning never blocks (FR-6.3, FR-6.4). */
@Component({
  selector: 'app-assignee-select',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Field],
  styles: `
    :host { display: grid; gap: 4px; }
    .warn { color: var(--risk); font-size: 12px; }
  `,
  template: `
    <select appField aria-label="Assignee" [disabled]="disabled()" (change)="changed.emit($any($event.target).value || null)">
      <option value="" [selected]="!value()">Unassigned</option>
      @if (suggested().length) {
        <optgroup label="Suggested">
          @for (o of suggested(); track o.userId) {
            <option [value]="o.userId" [selected]="o.userId === value()">{{ o.name }} · {{ o.reason }}</option>
          }
        </optgroup>
      }
      @for (p of others(); track p.userId) {
        <option [value]="p.userId" [selected]="p.userId === value()">{{ p.name }}{{ note(p.userId) }}</option>
      }
    </select>
    @if (picked(); as o) {
      @if (o.warning) {
        <span class="warn" role="status">{{ o.name }}: {{ o.warning }}</span>
      }
    }
  `,
})
export class AssigneeSelect {
  /** The project. */
  readonly projectId = input.required<string>();
  /** A saved ticket's id, or the ticket being written. */
  readonly ticket = input.required<string | TicketDraft>();
  /** Changes when a saved ticket changed, to read the numbers again. */
  readonly stamp = input<unknown>();
  /** People who can be picked. */
  readonly people = input.required<Person[]>();
  /** Current assignee. */
  readonly value = input<string | null>(null);
  /** Read-only. */
  readonly disabled = input(false);
  /** The new assignee, or null. */
  readonly changed = output<string | null>();
  /** Workload API client. */
  private readonly api = inject(WorkloadApi);
  /** Load and reasons per person; empty until known. */
  protected readonly options = signal<AssigneeOption[]>([]);
  /** Suggested people the user may pick. */
  protected readonly suggested = computed(() => this.options().filter((o) => o.reason && this.people().some((p) => p.userId === o.userId)));
  /** Everyone else. */
  protected readonly others = computed(() => this.people().filter((p) => !this.suggested().some((o) => o.userId === p.userId)));
  /** The current assignee's numbers. */
  protected readonly picked = computed(() => this.options().find((o) => o.userId === this.value()));

  /** Reads the numbers, a moment after the last keystroke. */
  constructor() {
    effect((done) => {
      const [projectId, ticket] = [this.projectId(), this.ticket()];
      this.stamp();
      if (!projectId || this.disabled()) {
        this.options.set([]);
        return;
      }
      let stale = false;
      const wait = setTimeout(
        // Only a help: without it the list still works.
        () => void this.api.assignees(projectId, ticket).then((o) => !stale && this.options.set(o), () => undefined),
        typeof ticket === 'string' ? 0 : 400,
      );
      done(() => {
        stale = true;
        clearTimeout(wait);
      });
    });
  }

  /**
   * ", on leave" or ", over capacity" after a name.
   * @param userId The person.
   */
  protected note(userId: string): string {
    const o = this.options().find((x) => x.userId === userId);
    return o?.onLeave ? ' · on leave' : o?.warning ? ' · over capacity' : '';
  }
}
