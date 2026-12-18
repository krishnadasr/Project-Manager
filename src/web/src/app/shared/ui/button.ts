import { Directive, input } from '@angular/core';

export type ButtonKind = '' | 'primary' | 'icon' | 'flat' | 'danger';

/**
 * Canvas glass button. `<button appButton>`, `<button appButton="primary">`,
 * icon button: `<button appButton="icon" aria-label="…">` (the label is required for a11y).
 */
@Directive({
  selector: 'button[appButton], a[appButton]',
  host: {
    class: 'btn',
    '[class.pri]': "appButton() === 'primary'",
    '[class.icon]': "appButton() === 'icon'",
    '[class.flat]': "appButton() === 'flat'",
    '[class.danger]': "appButton() === 'danger'",
  },
})
export class Button {
  /** Button style: "" (default), primary, icon, flat or danger. */
  readonly appButton = input<ButtonKind>('');
}

/** Text field, select or textarea styled per canvas. Wrap in `<label class="label">` for the visible label. */
@Directive({
  selector: 'input[appField], select[appField], textarea[appField]',
  host: { class: 'field' },
})
export class Field {}
