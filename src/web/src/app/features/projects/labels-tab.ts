import { ChangeDetectionStrategy, Component, effect, inject, input, signal } from '@angular/core';
import { problem } from '../../core/api/api';
import { AskData, ask } from '../../shared/ui/ask-dialog';
import { Badge } from '../../shared/ui/avatar-badge';
import { Button, Field } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { Overlays } from '../../shared/ui/overlays';
import { Toasts } from '../../shared/ui/toast';
import { Label, LabelsApi } from '../tickets/labels';

/** "Take it off" in the delete dialog. A label never has a comma, so this is never a label's name. */
const TAKE_OFF = ',';

/** Project settings → Labels: the labels offered on tickets. */
@Component({
  selector: 'app-labels-tab',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Badge, Button, Field, Icon],
  styles: `
    ul { list-style: none; margin: 0; padding: 0; }
    li { display: flex; align-items: center; gap: 10px; min-height: 48px; padding: 4px 0; border-bottom: 1px solid var(--line); }
    li app-badge { white-space: normal; overflow-wrap: anywhere; }
  `,
  template: `
    <section class="card stack" style="max-width:820px">
      <h2>Labels</h2>
      <div class="mut">People pick from these on every ticket. A new label typed on a ticket joins the list for as long as a ticket uses it.</div>
      @if (canEdit()) {
        <form class="row-wrap" (submit)="$event.preventDefault(); add(name)">
          <input appField #name class="grow" aria-label="New label" placeholder="New label, e.g. payments" maxlength="40" autocomplete="off" />
          <button appButton="primary" type="submit" [disabled]="busy()"><app-icon name="plus" [size]="16" />Add label</button>
        </form>
      }
      @if (error()) {
        <div class="alert" role="alert">{{ error() }}</div>
      }
      <ul aria-label="Labels">
        @for (l of labels(); track l.name) {
          <li>
            <app-badge>{{ l.name }}</app-badge>
            <span class="grow"></span>
            <span class="mut small num nowrap">{{ l.tickets === 0 ? 'Not used yet' : l.tickets === 1 ? '1 ticket' : l.tickets + ' tickets' }}</span>
            @if (canEdit()) {
              <button appButton="icon" type="button" [attr.aria-label]="'Rename ' + l.name" [disabled]="busy()" (click)="rename(l)"><app-icon name="edit" [size]="16" /></button>
              <button appButton="icon" type="button" [attr.aria-label]="'Delete ' + l.name" [disabled]="busy()" (click)="remove(l)"><app-icon name="trash" [size]="16" /></button>
            }
          </li>
        } @empty {
          <li class="mut">No labels yet.</li>
        }
      </ul>
    </section>
  `,
})
export class LabelsTab {
  /** The project. */
  readonly projectId = input.required<string>();
  /** True when the user may change labels (project.settings.edit). */
  readonly canEdit = input(false);
  private readonly api = inject(LabelsApi);
  private readonly overlays = inject(Overlays);
  private readonly toasts = inject(Toasts);
  protected readonly labels = signal<Label[]>([]);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  /** Loads when the project changes. */
  constructor() {
    effect(() => void this.run(() => Promise.resolve()));
  }

  /**
   * Adds the typed label.
   * @param box The text box.
   */
  protected async add(box: HTMLInputElement): Promise<void> {
    if (box.value.trim() && (await this.run(() => this.api.add(this.projectId(), box.value)))) box.value = '';
  }

  /**
   * Asks for a new name; an existing one asks again before the two are merged.
   * @param l The label.
   */
  protected async rename(l: Label): Promise<void> {
    const body = l.tickets ? `It changes on ${this.tickets(l)} and in saved filters.` : 'No ticket uses it yet.';
    const to = await ask(this.overlays, { title: `Rename “${l.name}”`, body, confirm: 'Rename', value: l.name, label: 'Name' });
    if (typeof to !== 'string' || to.toLowerCase() === l.name) return;
    const same = this.labels().find((x) => x.name === to.toLowerCase());
    if (same && !(await ask(this.overlays, { title: `Merge into “${same.name}”?`, body: `“${same.name}” is a label already. Tickets with “${l.name}” get “${same.name}” instead. This can’t be split again.`, confirm: 'Merge labels' }))) return;
    if (await this.run(() => this.api.rename(this.projectId(), l.name, to))) this.toasts.show(same ? `Merged into “${same.name}”.` : `Renamed to “${to.toLowerCase()}”.`);
  }

  /**
   * Asks, then deletes. For a label in use the user picks what its tickets get instead.
   * @param l The label.
   */
  protected async remove(l: Label): Promise<void> {
    const data: AskData = l.tickets
      ? {
          title: `Delete “${l.name}”?`, body: `It is on ${this.tickets(l)}. Each ticket’s history keeps the old label.`, confirm: 'Delete label', danger: true, value: TAKE_OFF, label: 'On those tickets',
          choices: [{ value: TAKE_OFF, label: 'Take it off' }, ...this.labels().filter((x) => x !== l).map((x) => ({ value: x.name, label: `Replace with “${x.name}”` }))],
        }
      : { title: `Delete “${l.name}”?`, body: 'No ticket uses it.', confirm: 'Delete label', danger: true };
    const answer = await ask(this.overlays, data);
    if (!answer) return;
    const to = typeof answer === 'string' && answer !== TAKE_OFF ? answer : undefined;
    if (await this.run(() => this.api.remove(this.projectId(), l.name, to))) this.toasts.show(`Deleted “${l.name}”.`);
  }

  /**
   * "1 ticket" or "12 tickets".
   * @param l The label.
   */
  private tickets(l: Label): string {
    return l.tickets === 1 ? '1 ticket' : `${l.tickets} tickets`;
  }

  /**
   * Runs a change and reloads the list; false (and a message) when it failed.
   * @param change The change.
   */
  private async run(change: () => Promise<unknown>): Promise<boolean> {
    const id = this.projectId();
    this.busy.set(true);
    this.error.set(null);
    try {
      await change();
      this.labels.set(await this.api.list(id));
      return true;
    } catch (e) {
      this.error.set(problem(e).title);
      return false;
    } finally {
      this.busy.set(false);
    }
  }
}
