import { CdkDrag, CdkDragDrop, CdkDragHandle, CdkDropList, moveItemInArray } from '@angular/cdk/drag-drop';
import { ChangeDetectionStrategy, Component, computed, input, linkedSignal, output } from '@angular/core';
import { DashboardScope } from '../../core/api/work';
import { Button } from '../../shared/ui/button';
import { WidgetId, WidgetPlace, widgetsOf } from './widgets';

/** Customize dashboard (canvas DashboardCustomize, FR-8.5): drag to move, drag the corner to resize, add from the library. Arrow keys do both. */
@Component({
  selector: 'app-customize',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Button, CdkDrag, CdkDragHandle, CdkDropList],
  styles: `
    .wrap { display: grid; grid-template-columns: minmax(0, 1fr) 280px; gap: 16px; align-items: start; }
    .grid { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 12px; }
    .w { position: relative; border: 1.5px dashed var(--line); border-radius: 14px; background: var(--card); min-height: 108px; padding: 12px; display: flex; flex-direction: column; gap: 8px; }
    .w.s2 { grid-column: span 2; } .w.s3 { grid-column: span 3; }
    .top { display: flex; align-items: center; gap: 8px; }
    .handle, .corner { all: unset; box-sizing: border-box; color: var(--mut); display: inline-flex; align-items: center; justify-content: center; border-radius: 8px; }
    .handle { cursor: grab; width: 28px; height: 28px; font-weight: 700; letter-spacing: -1px; }
    .corner { position: absolute; right: 2px; bottom: 2px; width: 28px; height: 28px; cursor: ew-resize; touch-action: none; }
    .corner::after { content: ''; width: 10px; height: 10px; border-right: 2px solid currentColor; border-bottom: 2px solid currentColor; }
    :is(.handle, .corner):focus-visible { outline: 2px solid var(--pri); }
    .lib { display: flex; align-items: center; gap: 8px; min-height: 40px; border-bottom: 1px solid var(--line); }
    .cdk-drag-placeholder { opacity: 0.35; }
    @media (max-width: 1100px) { .wrap { grid-template-columns: minmax(0, 1fr); } }
  `,
  template: `
    <div class="page-head">
      <div class="grow">
        <h1>Customize dashboard</h1>
        <div class="mut small">Drag a widget by its handle to move it, or its corner to resize it. The arrow keys work too. The layout is saved for you only.</div>
      </div>
      <button appButton type="button" (click)="closed.emit()">Cancel</button>
      <button appButton type="button" [disabled]="busy()" (click)="save.emit(null)">Reset to default</button>
      <button appButton="primary" type="button" [disabled]="busy()" (click)="save.emit(items())">Save layout</button>
    </div>
    <div class="wrap">
      <div class="grid" #grid cdkDropList cdkDropListOrientation="mixed" (cdkDropListDropped)="drop($event)">
        @for (w of items(); track w.id; let i = $index) {
          <div class="w" [class.s2]="w.width === 2" [class.s3]="w.width === 3" cdkDrag>
            <div class="top">
              <button type="button" class="handle" cdkDragHandle [attr.aria-label]="'Move ' + name(w.id) + ', position ' + (i + 1) + ' of ' + items().length" (keydown)="moveKey($event, i)">::</button>
              <b class="grow">{{ name(w.id) }}</b>
              <button appButton="flat" type="button" [attr.aria-label]="'Remove ' + name(w.id)" (click)="remove(w.id)">Remove</button>
            </div>
            <span class="mut small">{{ w.width === 1 ? '1 column' : w.width + ' columns' }}, drag the corner to resize</span>
            <button type="button" class="corner" role="slider" aria-valuemin="1" aria-valuemax="3" [attr.aria-valuenow]="w.width" [attr.aria-valuetext]="w.width + ' of 3 columns'" [attr.aria-label]="'Width of ' + name(w.id)"
              (keydown)="sizeKey($event, w)" (pointerdown)="$event.stopPropagation(); $any($event.target).setPointerCapture($event.pointerId)" (pointermove)="resize($event, w, grid)"></button>
          </div>
        } @empty {
          <div class="mut" style="grid-column:1/-1">No widgets. Add one from the library.</div>
        }
      </div>
      <section class="box stack" aria-label="Widget library" style="padding:16px;gap:0">
        <h2 style="margin:0 0 8px">Widget library</h2>
        @for (w of library(); track w.id) {
          <div class="lib">
            <span class="grow">{{ w.label }}</span>
            @if (w.added) {
              <span class="mut small">Added</span>
            } @else {
              <button appButton="flat" type="button" [attr.aria-label]="'Add ' + w.label" (click)="add(w.id, w.width)">Add</button>
            }
          </div>
        }
      </section>
    </div>
  `,
})
export class Customize {
  /** Dashboard scope being edited. */
  readonly scope = input.required<DashboardScope>();
  /** The layout now. */
  readonly layout = input.required<WidgetPlace[]>();
  /** A save is running. */
  readonly busy = input(false);
  /** The new layout; null = the default. */
  readonly save = output<WidgetPlace[] | null>();
  /** Leave without saving. */
  readonly closed = output<void>();
  /** The layout as edited. */
  protected readonly items = linkedSignal(() => this.layout());
  /** Every widget of the scope and whether it is on the grid. */
  protected readonly library = computed(() => widgetsOf(this.scope()).map((w) => ({ ...w, added: this.items().some((i) => i.id === w.id) })));

  /**
   * Widget name.
   * @param id The widget.
   */
  protected name(id: WidgetId): string {
    return this.library().find((w) => w.id === id)?.label ?? id;
  }

  /**
   * A widget was dropped somewhere else.
   * @param e The drop.
   */
  protected drop(e: CdkDragDrop<unknown>): void {
    this.move(e.previousIndex, e.currentIndex);
  }

  /**
   * Arrow keys on the handle.
   * @param e The key press.
   * @param i The widget's place.
   */
  protected moveKey(e: KeyboardEvent, i: number): void {
    const by = arrow(e);
    if (!by || i + by < 0 || i + by >= this.items().length) return;
    e.preventDefault();
    const handle = e.currentTarget as HTMLElement;
    this.move(i, i + by);
    // The row moves in the page, which drops the focus in some browsers.
    setTimeout(() => handle.focus());
  }

  /**
   * Arrow keys on the corner.
   * @param e The key press.
   * @param w The widget.
   */
  protected sizeKey(e: KeyboardEvent, w: WidgetPlace): void {
    const by = arrow(e);
    if (!by) return;
    e.preventDefault();
    this.size(w, w.width + by);
  }

  /**
   * The corner is being dragged: the width follows the pointer in whole columns.
   * @param e The pointer.
   * @param w The widget.
   * @param grid The grid element.
   */
  protected resize(e: PointerEvent, w: WidgetPlace, grid: HTMLElement): void {
    const corner = e.target as HTMLElement;
    if (!corner.hasPointerCapture(e.pointerId)) return;
    this.size(w, Math.round((e.clientX - corner.parentElement!.getBoundingClientRect().left) / (grid.clientWidth / 3)));
  }

  /**
   * Takes a widget off the grid.
   * @param id The widget.
   */
  protected remove(id: WidgetId): void {
    this.items.update((list) => list.filter((w) => w.id !== id));
  }

  /**
   * Puts a widget at the end.
   * @param id The widget.
   * @param width Its default width.
   */
  protected add(id: WidgetId, width: number): void {
    this.items.update((list) => [...list, { id, width }]);
  }

  /**
   * Moves a widget.
   * @param from Old place.
   * @param to New place.
   */
  private move(from: number, to: number): void {
    this.items.update((list) => {
      const next = [...list];
      moveItemInArray(next, from, to);
      return next;
    });
  }

  /**
   * Sets a width between 1 and 3 columns.
   * @param w The widget.
   * @param width Wanted width.
   */
  private size(w: WidgetPlace, width: number): void {
    const next = Math.min(3, Math.max(1, width));
    if (next !== w.width) this.items.update((list) => list.map((x) => (x.id === w.id ? { ...x, width: next } : x)));
  }
}

/**
 * -1 for left/up, 1 for right/down, 0 for another key.
 * @param e The key press.
 */
function arrow(e: KeyboardEvent): number {
  return ['ArrowLeft', 'ArrowUp'].includes(e.key) ? -1 : ['ArrowRight', 'ArrowDown'].includes(e.key) ? 1 : 0;
}
