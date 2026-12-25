import { Directive, ElementRef, afterRenderEffect, inject, input } from '@angular/core';

/** Scrolls the selected tab of a side-scrolling tab strip into view (phones). */
@Directive({ selector: '[appInView]' })
export class InView {
  /** True on the selected tab. */
  readonly appInView = input.required<boolean>();

  /** Scrolls whenever this becomes the selected tab. */
  constructor() {
    const el = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
    afterRenderEffect(() => {
      if (this.appInView()) el.scrollIntoView?.({ inline: 'center', block: 'nearest' });
    });
  }
}
