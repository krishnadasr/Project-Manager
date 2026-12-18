import { ChangeDetectionStrategy, Component, ElementRef, inject, input } from '@angular/core';

export type Tone = 'ok' | 'risk' | 'block' | 'late' | 'watch' | 'pri';

/** Glass card: rim light, top sheen, optional status tint, cursor spotlight. `clear` = Project health card only. */
@Component({
  selector: 'app-card',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    class: 'card',
    '[class.tint]': '!!tint()',
    '[class.clear]': 'clear()',
    '[style.--tc]': "tint() ? 'var(--' + tint() + ')' : null",
    '(pointermove)': 'spot($event)',
  },
  template: '<ng-content />',
})
export class Card {
  /** Status colour tint, e.g. "blocked"; none = plain. */
  readonly tint = input<Tone>();
  /** True for clear glass (Project health card). */
  readonly clear = input(false);
  /** The card element (for the spotlight position). */
  private readonly el = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;

  /**
   * Moves the card's cursor spotlight to the pointer.
   * @param e The pointer event.
   */
  protected spot(e: PointerEvent): void {
    const r = this.el.getBoundingClientRect();
    this.el.style.setProperty('--mx', `${e.clientX - r.left}px`);
    this.el.style.setProperty('--my', `${e.clientY - r.top}px`);
  }
}
