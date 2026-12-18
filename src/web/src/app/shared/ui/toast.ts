import { ChangeDetectionStrategy, Component, Injectable, inject, signal } from '@angular/core';
import { Button } from './button';
import { Icon } from './icon';

export interface ToastItem {
  id: number;
  text: string;
}

@Injectable({ providedIn: 'root' })
export class Toasts {
  /** Toasts on screen. */
  readonly items = signal<ToastItem[]>([]);
  /** Last toast id given out. */
  private next = 0;

  /**
   * Shows a toast that hides itself.
   * @param text Message.
   * @param ms How long it stays, in ms.
   */
  show(text: string, ms = 4000): void {
    const id = ++this.next;
    this.items.update((l) => [...l, { id, text }]);
    setTimeout(() => this.dismiss(id), ms);
  }

  /**
   * Hides a toast.
   * @param id The toast id.
   */
  dismiss(id: number): void {
    this.items.update((l) => l.filter((t) => t.id !== id));
  }
}

/** Placed once in the shell. Polite live region so screen readers announce toasts. */
@Component({
  selector: 'app-toast-host',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Button, Icon],
  template: `
    <div class="toasts" role="status" aria-live="polite">
      @for (t of toasts.items(); track t.id) {
        <div class="toast" animate.enter="toast-in" animate.leave="toast-out">
          <span style="flex:1">{{ t.text }}</span>
          <button appButton="icon" class="flat" aria-label="Dismiss" (click)="toasts.dismiss(t.id)">
            <app-icon name="close" [size]="16" />
          </button>
        </div>
      }
    </div>
  `,
})
export class ToastHost {
  /** Shows toast messages. */
  protected readonly toasts = inject(Toasts);
}
