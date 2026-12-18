import { ChangeDetectionStrategy, Component, ElementRef, SecurityContext, afterNextRender, inject, input, output, viewChild } from '@angular/core';
import { DomSanitizer } from '@angular/platform-browser';
import { Button } from '../../shared/ui/button';

/**
 * Light rich text: bold, italic, bullet list. Emits HTML; the server stores it and the app shows it
 * only through Angular's sanitizer ([innerHTML]).
 * shortcut: uses document.execCommand (deprecated but universally supported); swap for a small editor lib if formatting needs grow.
 */
@Component({
  selector: 'app-rich-text',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Button],
  styles: `
    :host { display: block; }
    .bar { display: flex; gap: 4px; margin-bottom: 6px; }
    .bar button { min-width: 32px; }
    .area { min-height: 96px; max-height: 320px; overflow: auto; padding: 10px 12px; line-height: 1.5; }
    .area:empty::before { content: attr(data-placeholder); color: var(--mut); }
  `,
  template: `
    @if (!readonly()) {
      <div class="bar" role="toolbar" [attr.aria-label]="label() + ' formatting'">
        <button appButton="flat" type="button" aria-label="Bold" (mousedown)="$event.preventDefault()" (click)="format('bold')"><b>B</b></button>
        <button appButton="flat" type="button" aria-label="Italic" (mousedown)="$event.preventDefault()" (click)="format('italic')"><i>I</i></button>
        <button appButton="flat" type="button" aria-label="Bullet list" (mousedown)="$event.preventDefault()" (click)="format('insertUnorderedList')">•</button>
      </div>
    }
    <div
      #area
      class="field area"
      role="textbox"
      aria-multiline="true"
      [attr.aria-label]="label()"
      [attr.data-placeholder]="placeholder()"
      [attr.contenteditable]="readonly() ? 'false' : 'true'"
      (input)="emit()"
      (blur)="committed.emit(html())"
    ></div>
  `,
})
export class RichText {
  /** Starting HTML. */
  readonly value = input<string | null>('');
  /** Accessible label of the editor. */
  readonly label = input('Description');
  /** Hint shown while empty. */
  readonly placeholder = input('');
  /** True to show without editing. */
  readonly readonly = input(false);
  /** Emits the HTML after each edit. */
  readonly changed = output<string>();
  /** Fires on blur, for save-on-leave editors. */
  readonly committed = output<string>();
  /** The editable element. */
  private readonly area = viewChild.required<ElementRef<HTMLDivElement>>('area');

  /** Cleans HTML before it goes into the page. */
  private readonly sanitizer = inject(DomSanitizer);

  /** Puts the sanitized starting HTML into the editor after first render. */
  constructor() {
    // Stored HTML may come from another user: sanitize exactly as [innerHTML] would before putting it in the DOM.
    afterNextRender(() => (this.area().nativeElement.innerHTML = this.sanitizer.sanitize(SecurityContext.HTML, this.value() ?? '') ?? ''));
  }

  /**
   * Applies bold, italic or a bullet list.
   * @param command The formatting command.
   */
  protected format(command: 'bold' | 'italic' | 'insertUnorderedList'): void {
    document.execCommand(command);
    this.emit();
  }

  /** Sends the current HTML out. */
  protected emit(): void {
    this.changed.emit(this.html());
  }

  /** Editor HTML, or "" when there is no text. */
  private html(): string {
    const el = this.area().nativeElement;
    return el.textContent?.trim() ? el.innerHTML : '';
  }
}
