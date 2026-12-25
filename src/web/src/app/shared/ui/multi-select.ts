import { CdkConnectedOverlay, CdkOverlayOrigin } from '@angular/cdk/overlay';
import { ChangeDetectionStrategy, Component, computed, input, model, signal } from '@angular/core';
import { Icon } from './icon';

/** One choice of a multi-select. */
export interface Option {
  value: string;
  label: string;
}

/** Drop-down of checkboxes for "any of these" filters and for picking people. Native checkboxes, so keyboard and screen readers just work. */
@Component({
  selector: 'app-multi-select',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CdkConnectedOverlay, CdkOverlayOrigin, Icon],
  styles: `
    .trigger { display: inline-flex; align-items: center; justify-content: space-between; gap: 6px; max-width: 200px; cursor: pointer; white-space: nowrap; }
    .trigger span { overflow: hidden; text-overflow: ellipsis; }
    .panel { max-height: min(320px, 60vh); overflow: auto; margin: 0; }
    label { display: flex; align-items: center; gap: 8px; padding: 7px 10px; border-radius: 9px; cursor: pointer; }
    label:hover { background: var(--pri-soft); }
    .empty { padding: 8px 10px; }
  `,
  template: `
    <button type="button" class="field trigger" cdkOverlayOrigin #origin="cdkOverlayOrigin" aria-haspopup="true" [attr.aria-expanded]="open()" (click)="open.set(!open())">
      <span>{{ label() }}: {{ summary() }}</span><app-icon name="chevronDown" [size]="14" />
    </button>
    <ng-template cdkConnectedOverlay [cdkConnectedOverlayOrigin]="origin" [cdkConnectedOverlayOpen]="open()" (overlayOutsideClick)="outside($event, origin)" (detach)="open.set(false)">
      <fieldset class="menu panel" [attr.aria-label]="label()">
        @for (o of options(); track o.value) {
          <label><input type="checkbox" [checked]="value().includes(o.value)" (change)="toggle(o.value)" />{{ o.label }}</label>
        } @empty {
          <span class="mut empty">Nothing to pick yet.</span>
        }
      </fieldset>
    </ng-template>
  `,
})
export class MultiSelect {
  /** What is filtered, e.g. "Status". */
  readonly label = input.required<string>();
  /** Shown when nothing is ticked: "all" in a filter. */
  readonly empty = input('all');
  /** The choices. */
  readonly options = input.required<readonly Option[]>();
  /** Ticked values. */
  readonly value = model<string[]>([]);
  /** True while the list is shown. */
  protected readonly open = signal(false);
  /** The empty text, the one name, or a count. */
  protected readonly summary = computed(() => {
    const v = this.value();
    return v.length === 0 ? this.empty() : v.length === 1 ? (this.options().find((o) => o.value === v[0])?.label ?? '1 selected') : `${v.length} selected`;
  });

  /**
   * Ticks or unticks a value.
   * @param v The value.
   */
  protected toggle(v: string): void {
    this.value.update((l) => (l.includes(v) ? l.filter((x) => x !== v) : [...l, v]));
  }

  /**
   * Closes on a click elsewhere (the trigger toggles by itself).
   * @param e The click.
   * @param origin The trigger.
   */
  protected outside(e: MouseEvent, origin: CdkOverlayOrigin): void {
    if (!(origin.elementRef.nativeElement as HTMLElement).contains(e.target as Node)) this.open.set(false);
  }
}
