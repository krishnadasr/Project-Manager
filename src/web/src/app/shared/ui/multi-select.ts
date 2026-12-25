import { CdkConnectedOverlay, CdkOverlayOrigin } from '@angular/cdk/overlay';
import { ChangeDetectionStrategy, Component, ElementRef, afterRenderEffect, computed, input, model, output, signal, viewChild } from '@angular/core';
import { Icon } from './icon';

/** One choice of a multi-select. */
export interface Option {
  value: string;
  label: string;
}

/** Drop-down of checkboxes for "any of these" filters, labels and picking people. Native checkboxes, so keyboard and screen readers just work. */
@Component({
  selector: 'app-multi-select',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CdkConnectedOverlay, CdkOverlayOrigin, Icon],
  styles: `
    .trigger:not(.phrase) { display: inline-flex; align-items: center; justify-content: space-between; gap: 6px; max-width: 200px; cursor: pointer; white-space: nowrap; }
    :host(.wide) .trigger { width: 100%; max-width: none; }
    .trigger span { overflow: hidden; text-overflow: ellipsis; }
    .trigger:disabled { cursor: default; opacity: .7; }
    .panel { max-width: min(320px, calc(100vw - 24px)); max-height: min(320px, 60vh); overflow: auto; margin: 0; }
    .panel:focus { outline: none; }
    label { display: flex; align-items: center; gap: 8px; padding: 7px 10px; border-radius: 9px; cursor: pointer; overflow-wrap: anywhere; }
    label:hover { background: var(--pri-soft); }
    .find { flex: none; margin-bottom: 4px; }
    .empty { padding: 8px 10px; }
  `,
  template: `
    <button type="button" class="trigger" [class.field]="!phrase()" [class.phrase]="phrase()" cdkOverlayOrigin #origin="cdkOverlayOrigin" #trigger aria-haspopup="true" [attr.aria-expanded]="open()"
      [attr.aria-label]="join() ? label() + ': ' + summary() : null" [disabled]="disabled()" (click)="open() ? close() : show()">
      <span>{{ join() ? '' : label() + ': ' }}{{ summary() }}</span>@if (!phrase()) {<app-icon name="chevronDown" [size]="14" />}
    </button>
    <ng-template cdkConnectedOverlay [cdkConnectedOverlayOrigin]="origin" [cdkConnectedOverlayOpen]="open()" (overlayOutsideClick)="outside($event, origin)" (attach)="focusFirst()" (detach)="hidden()">
      <fieldset class="menu panel" tabindex="-1" #panel [attr.aria-label]="label()">
        @if (creatable() || options().length > 8) {
          <input class="field find" type="search" autocomplete="off" maxlength="40" [placeholder]="creatable() ? 'Find or add' : 'Find'" [attr.aria-label]="(creatable() ? 'Find or add: ' : 'Find: ') + label()"
            [value]="text()" (input)="text.set($any($event.target).value)" (keydown.enter)="$event.preventDefault(); enter()" />
        }
        @for (o of shown(); track o.value) {
          <label><input type="checkbox" [checked]="value().includes(o.value)" (change)="toggle(o.value)" />{{ o.label }}</label>
        } @empty {
          @if (!addable()) { <span class="mut empty">{{ text().trim() ? 'No match.' : 'Nothing to pick yet.' }}</span> }
        }
        @if (addable(); as a) {
          <button type="button" class="menu-item" (click)="add(a)"><app-icon name="plus" [size]="14" />Add “{{ a }}”</button>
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
  /** Read-only. */
  readonly disabled = input(false);
  /** Set to show the picked names themselves, joined with this (" or "), in place of "Label: 2 selected". */
  readonly join = input('');
  /** Looks like a word of a sentence, not like a box. */
  readonly phrase = input(false);
  /** New values can be typed (labels). Stored in lower case. */
  readonly creatable = input(false);
  /** The list opened (load choices now). */
  readonly opened = output();
  /** The list closed (save now). */
  readonly closed = output();
  /** True while the list is shown. */
  protected readonly open = signal(false);
  /** Text in the find box. */
  protected readonly text = signal('');
  private readonly panel = viewChild<ElementRef<HTMLElement>>('panel');
  private readonly overlay = viewChild(CdkConnectedOverlay);
  private readonly trigger = viewChild.required<ElementRef<HTMLElement>>('trigger');

  /** The choices, with typed ones that are not in the list yet. */
  private readonly all = computed(() => {
    const known = this.options();
    return this.creatable() ? [...known, ...this.value().filter((v) => !known.some((o) => o.value === v)).map((v) => ({ value: v, label: v }))] : known;
  });
  /** Choices that match the find box. */
  protected readonly shown = computed(() => this.all().filter((o) => o.label.toLowerCase().includes(this.text().trim().toLowerCase())));
  /** The typed text when it can be added as a new value. */
  protected readonly addable = computed(() => {
    const t = this.text().trim().toLowerCase();
    return this.creatable() && t && !/[,;]/.test(t) && !this.all().some((o) => o.value === t) ? t : '';
  });
  /** The empty text, the picked names, or a count. */
  protected readonly summary = computed(() => {
    const v = this.value();
    const name = (x: string) => this.all().find((o) => o.value === x)?.label;
    if (!v.length) return this.empty();
    if (this.join()) return v.slice(0, 3).map((x) => name(x) ?? 'something removed').join(this.join()) + (v.length > 3 ? ` +${v.length - 3}` : '');
    return v.length === 1 ? (name(v[0]) ?? '1 selected') : `${v.length} selected`;
  });

  /** Choices that load after opening make the list taller: place it again so it stays on the screen. */
  constructor() {
    afterRenderEffect(() => {
      this.shown();
      this.overlay()?.overlayRef?.updatePosition();
    });
  }

  /** Opens the list. */
  protected show(): void {
    this.text.set('');
    this.open.set(true);
    this.opened.emit();
  }

  /** Moves the focus into the list; on touch screens not into the find box, which would open the keyboard over the choices. */
  protected focusFirst(): void {
    const panel = this.panel()?.nativeElement;
    (matchMedia('(pointer: coarse)').matches ? panel : (panel?.querySelector('input') ?? panel))?.focus();
  }

  /** Closes the list. Tells it at once, so a click on "Save" while the list is open saves the new values. */
  protected close(): void {
    if (!this.open()) return;
    this.open.set(false);
    this.closed.emit();
  }

  /** After closing (also by Escape): gives the focus back, unless a click already put it somewhere else. */
  protected hidden(): void {
    this.close();
    if (document.activeElement === document.body) this.trigger().nativeElement.focus();
  }

  /**
   * Ticks or unticks a value.
   * @param v The value.
   */
  protected toggle(v: string): void {
    this.value.update((l) => (l.includes(v) ? l.filter((x) => x !== v) : [...l, v]));
  }

  /**
   * Adds a typed value.
   * @param v The value.
   */
  protected add(v: string): void {
    this.toggle(v);
    this.text.set('');
    // The binding can miss text typed and entered between two renders.
    const find = this.panel()?.nativeElement.querySelector<HTMLInputElement>('.find');
    if (find) find.value = '';
  }

  /** Enter in the find box: adds the text, or ticks the only match. */
  protected enter(): void {
    const exact = this.all().find((o) => o.label.toLowerCase() === this.text().trim().toLowerCase());
    const pick = exact?.value ?? (this.addable() || (this.shown().length === 1 ? this.shown()[0].value : ''));
    if (pick) this.add(pick);
  }

  /**
   * Closes on a click elsewhere (the trigger toggles by itself).
   * @param e The click.
   * @param origin The trigger.
   */
  protected outside(e: MouseEvent, origin: CdkOverlayOrigin): void {
    if (!(origin.elementRef.nativeElement as HTMLElement).contains(e.target as Node)) this.close();
  }
}
