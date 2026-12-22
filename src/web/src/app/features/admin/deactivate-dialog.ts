import { DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { problem } from '../../core/api/api';
import { Button, Field } from '../../shared/ui/button';
import { roleLabel } from '../projects/projects.api';
import { AdminApi, HandoverSeat } from './admin.api';

/** Deactivate someone: first who takes over in each project, then the confirm (FR-2.4). Closes with true when done. */
@Component({
  selector: 'app-deactivate-dialog',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Button, Field],
  styles: `
    .p { display: grid; grid-template-columns: minmax(0, 1fr) minmax(0, 220px); gap: 6px 12px; align-items: center; padding: 10px 0; border-top: 1px solid var(--line); }
    @media (max-width: 520px) { .p { grid-template-columns: minmax(0, 1fr); } }
  `,
  template: `
    <div class="stack" style="gap:14px">
      <h2>Deactivate {{ data.name }}?</h2>
      <div class="mut">They are signed out everywhere and can’t sign in. Their comments, activity and logged time stay. You can reactivate them later.</div>
      @if (seats(); as list) {
        @if (list.length) {
          <div>
            <b>Hand over their work</b>
            @for (s of list; track s.projectId) {
              <div class="p">
                <span>{{ s.name }}<div class="mut small">{{ s.openTickets }} open {{ s.openTickets === 1 ? 'ticket' : 'tickets' }}{{ s.role ? ' · ' + role(s.role) : '' }}{{ s.onlyManager ? ', the only one' : '' }}</div></span>
                <select appField [attr.aria-label]="'Who takes over in ' + s.name" (change)="pick(s, $any($event.target).value)">
                  <option value="">{{ needs(s) ? 'Pick a new Project Manager…' : s.openTickets ? 'Leave tickets unassigned' : 'Nobody' }}</option>
                  @for (o of s.others; track o.userId) {
                    <option [value]="o.userId">{{ o.name }}</option>
                  }
                </select>
              </div>
            }
          </div>
        } @else {
          <div class="mut small">They have no projects and no open tickets.</div>
        }
      } @else if (!error()) {
        <div class="mut">Checking their work…</div>
      }
      @if (error()) {
        <div class="alert" role="alert">{{ error() }}</div>
      }
      <div class="row-wrap" style="justify-content:flex-end">
        <button appButton type="button" (click)="ref.close()">Cancel</button>
        <button appButton="danger" type="button" [disabled]="busy() || !ready()" (click)="go()">Deactivate</button>
      </div>
    </div>
  `,
})
export class DeactivateDialog {
  /** This dialog. */
  protected readonly ref = inject<DialogRef<boolean>>(DialogRef);
  /** The person. */
  protected readonly data = inject<{ userId: string; name: string }>(DIALOG_DATA);
  /** Admin API client. */
  private readonly api = inject(AdminApi);
  /** Project role label. */
  protected readonly role = roleLabel;
  /** Projects to hand over; null while loading. */
  protected readonly seats = signal<HandoverSeat[] | null>(null);
  /** Project id → who takes over. */
  private readonly picks = signal<Record<string, string>>({});
  /** True while deactivating. */
  protected readonly busy = signal(false);
  /** Error text to show; null when none. */
  protected readonly error = signal<string | null>(null);
  /** True once every project that needs a new manager has one. */
  protected readonly ready = computed(() => this.seats()?.every((s) => !this.needs(s) || this.picks()[s.projectId]) ?? false);

  /** Reads what they leave behind. */
  constructor() {
    this.api.handover(this.data.userId).then((s) => this.seats.set(s), (e) => this.error.set(problem(e).title));
  }

  /**
   * True when the project would be left without a Project Manager although others could take over.
   * @param s The project.
   */
  protected needs(s: HandoverSeat): boolean {
    return s.onlyManager && s.others.length > 0;
  }

  /**
   * Picks who takes over.
   * @param s The project.
   * @param userId The person, or ''.
   */
  protected pick(s: HandoverSeat, userId: string): void {
    this.picks.update((p) => ({ ...p, [s.projectId]: userId }));
  }

  /** Deactivates them. */
  protected async go(): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await this.api.deactivate(this.data.userId, this.seats()!.map((s) => ({ projectId: s.projectId, toUserId: this.picks()[s.projectId] || null })));
      this.ref.close(true);
    } catch (e) {
      this.error.set(problem(e).title);
      this.busy.set(false);
    }
  }
}
