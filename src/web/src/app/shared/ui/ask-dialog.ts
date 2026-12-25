import { DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { Button, Field } from './button';
import { Icon } from './icon';
import { Overlays } from './overlays';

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
  /** Pick one of these in place of typing text (with `value` = the first pick). */
  choices?: readonly { value: string; label: string }[];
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
        <label class="label" for="ask-value"
          >{{ data.label ?? 'Name' }}
          @if (data.choices) {
            <select appField cdkFocusInitial id="ask-value" (change)="text.set($any($event.target).value)">
              @for (c of data.choices; track c.value) {
                <option [value]="c.value" [selected]="c.value === text()">{{ c.label }}</option>
              }
            </select>
          } @else {
            <input appField cdkFocusInitial id="ask-value" [value]="text()" (input)="text.set($any($event.target).value)" maxlength="200" autocomplete="off" />
          }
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

/**
 * Asks and waits: true or the text; undefined when cancelled.
 * @param overlays The overlay service.
 * @param data What to ask.
 */
export const ask = (overlays: Overlays, data: AskData): Promise<string | true | undefined> =>
  firstValueFrom(overlays.openDialog<string | true, AskData, AskDialog>(AskDialog, data, data.title).closed);
