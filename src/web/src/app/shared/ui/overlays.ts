import { Dialog, DialogRef } from '@angular/cdk/dialog';
import { createGlobalPositionStrategy } from '@angular/cdk/overlay';
import { ComponentType } from '@angular/cdk/portal';
import { Injectable, Injector, inject } from '@angular/core';

/**
 * Dialog and side panel, both on CDK Dialog (focus trap, Escape, aria-modal).
 * Menus use CDK Menu directly: `[cdkMenuTriggerFor]` + `<div cdkMenu class="menu">` + `<button cdkMenuItem class="menu-item">`.
 */
@Injectable({ providedIn: 'root' })
export class Overlays {
  private readonly dialog = inject(Dialog);
  private readonly injector = inject(Injector);

  openDialog<R, D, C>(component: ComponentType<C>, data?: D, ariaLabel?: string): DialogRef<R, C> {
    return this.dialog.open<R, D, C>(component, {
      data,
      ariaLabel,
      panelClass: 'ui-dialog',
      backdropClass: 'scrim',
    });
  }

  /** Right-hand side panel (e.g. ticket detail). Full width on mobile. */
  openSidePanel<R, D, C>(component: ComponentType<C>, data?: D, ariaLabel?: string): DialogRef<R, C> {
    return this.dialog.open<R, D, C>(component, {
      data,
      ariaLabel,
      panelClass: 'ui-side-panel',
      backdropClass: 'scrim',
      positionStrategy: createGlobalPositionStrategy(this.injector).right('0').top('0'),
    });
  }
}
