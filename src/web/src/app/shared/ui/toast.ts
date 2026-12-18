import { ChangeDetectionStrategy, Component, Injectable, inject, signal } from '@angular/core';
import { Button } from './button';
import { Icon } from './icon';

export interface ToastItem {
  id: number;
  text: string;
}

@Injectable({ providedIn: 'root' })
export class Toasts {
  readonly items = signal<ToastItem[]>([]);
  private next = 0;

  show(text: string, ms = 4000): void {
    const id = ++this.next;
    this.items.update((l) => [...l, { id, text }]);
    setTimeout(() => this.dismiss(id), ms);
  }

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
  protected readonly toasts = inject(Toasts);
}
