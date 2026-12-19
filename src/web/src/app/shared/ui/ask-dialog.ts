import { DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { Button, Field } from './button';
import { Icon } from './icon';

/** What the dialog asks. With `value` it shows a text box (rename); without, it is a yes/no confirm. */
export interface AskData {
  title: string;
  body?: string;
  /** Text of the confirm button. */
  confirm: string;
  /** Red confirm button (deletes). */
  danger?: boolean;
  /** Starting text; set to ask for text. */
  value?: string;
  /** Label of the text box. */
  label?: string;
}

/**
 * Confirm or one-line text dialog in place of the browser's confirm()/prompt().
 * Closes with true (confirm), the trimmed text (text box), or undefined (cancel).
 */
@Component({
  selector: 'app-ask-dialog',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Button, Field, Icon],
  template: `
    <form class="stack" (submit)="$event.preventDefault(); ok()">
      <div class="row-wrap">
        <h2 class="grow">{{ data.title }}</h2>
        <button appButton="icon" type="button" aria-label="Close" (click)="ref.close()"><app-icon name="close" /></button>
      </div>
      @if (data.body) {
        <div class="mut">{{ data.body }}</div>
      }
      @if (data.value !== undefined) {
        <label class="label"
          >{{ data.label ?? 'Name' }}
          <input appField [value]="text()" (input)="text.set($any($event.target).value)" maxlength="200" autocomplete="off" />
        </label>
      }
      <div class="row-wrap" style="justify-content:flex-end">
        <button appButton type="button" (click)="ref.close()">Cancel</button>
        <button [appButton]="data.danger ? 'danger' : 'primary'" type="submit" [disabled]="data.value !== undefined && !text().trim()">{{ data.confirm }}</button>
      </div>
    </form>
  `,
})
export class AskDialog {
  /** This dialog. */
  protected readonly ref = inject<DialogRef<string | true>>(DialogRef);
  /** What to ask. */
  protected readonly data = inject<AskData>(DIALOG_DATA);
  /** Text box value. */
  protected readonly text = signal(this.data.value ?? '');

  /** Closes with the answer. */
  protected ok(): void {
    this.ref.close(this.data.value !== undefined ? this.text().trim() : true);
  }
}
