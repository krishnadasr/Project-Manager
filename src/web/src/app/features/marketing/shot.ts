import { ChangeDetectionStrategy, Component, input } from '@angular/core';

/** Shot sizes (px) — WebP files in public/shots, made by scripts/shots.ts from the real app with demo data. */
export const SHOT_SIZE = { width: 1280, height: 800 } as const;

/** A product screenshot in a glass frame, in light and dark; CSS shows the one matching the theme (the hidden one is never fetched). */
@Component({
  selector: 'app-shot',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'lg mk-frame' },
  styles: `
    img { aspect-ratio: var(--shot-ratio, 8 / 5); object-fit: cover; object-position: var(--shot-x, 0) 0; }
  `,
  template: `
    @for (t of themes; track t) {
      <img
        class="mk-shot {{ t }}"
        [src]="'/shots/' + name() + '-' + t + '.webp'"
        [alt]="alt()"
        [attr.width]="size.width"
        [attr.height]="size.height"
        [attr.loading]="eager() && t === 'light' ? 'eager' : 'lazy'"
        [attr.fetchpriority]="eager() && t === 'light' ? 'high' : null"
        decoding="async"
      />
    }
  `,
})
export class Shot {
  /** Screenshot base name. */
  readonly name = input.required<string>();
  /** Alt text. */
  readonly alt = input.required<string>();
  /** Above the fold: load the light image at once. */
  readonly eager = input(false);
  /** Both themes. */
  protected readonly themes = ['light', 'dark'] as const;
  /** Intrinsic size (prevents layout shift). */
  protected readonly size = SHOT_SIZE;
}
