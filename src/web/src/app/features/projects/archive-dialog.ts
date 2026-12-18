import { DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { problem } from '../../core/api/api';
import { Button, Field } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { ProjectsApi } from './projects.api';

/** Canvas PSArchive: type the key to confirm. Closes with true when archived. */
@Component({
  selector: 'app-archive-dialog',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Button, Field, Icon],
  template: `
    <div class="stack">
      <div class="row-wrap">
        <h2 class="grow">Archive “{{ data.name }}”?</h2>
        <button appButton="icon" type="button" aria-label="Close" (click)="ref.close(false)"><app-icon name="close" /></button>
      </div>
      <ul class="mut" style="margin:0;padding-left:18px;display:grid;gap:4px">
        <li>The project becomes read-only and leaves boards, My Day and dashboards.</li>
        <li>Open tickets stay as they are; nothing is deleted.</li>
        <li>Members keep read access. Find it under Projects → Show archived.</li>
        <li>A Project Manager or Org Admin can restore it at any time.</li>
      </ul>
      <label class="label"
        >Type the key {{ data.key }} to confirm
        <input appField [value]="typed()" (input)="typed.set($any($event.target).value)" autocomplete="off" />
      </label>
      @if (error()) {
        <div class="alert" role="alert">{{ error() }}</div>
      }
      <div class="row-wrap" style="justify-content:flex-end">
        <button appButton type="button" (click)="ref.close(false)">Cancel</button>
        <button appButton="danger" type="button" [disabled]="typed().trim().toUpperCase() !== data.key || busy()" (click)="archive()">
          <app-icon name="archive" [size]="16" />Archive project
        </button>
      </div>
      <div class="mut small">Delete for good is separate: Org Owner only, after 30 days in archive.</div>
    </div>
  `,
})
export class ArchiveDialog {
  /** This dialog; closes with true once archived. */
  protected readonly ref = inject<DialogRef<boolean>>(DialogRef);
  /** The project to archive. */
  protected readonly data = inject<{ id: string; key: string; name: string }>(DIALOG_DATA);
  /** Projects API client. */
  private readonly api = inject(ProjectsApi);
  /** Key typed to confirm. */
  protected readonly typed = signal('');
  /** True while a request is running (disables buttons). */
  protected readonly busy = signal(false);
  /** Error text to show; null when none. */
  protected readonly error = signal<string | null>(null);

  /** Archives the project with the typed key, then closes the dialog. */
  protected async archive(): Promise<void> {
    this.busy.set(true);
    try {
      await this.api.archive(this.data.id, this.typed());
      this.ref.close(true);
    } catch (e) {
      this.error.set(problem(e).title);
      this.busy.set(false);
    }
  }
}
