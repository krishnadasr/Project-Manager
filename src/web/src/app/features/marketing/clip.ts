import { ChangeDetectionStrategy, Component, DestroyRef, ElementRef, afterNextRender, computed, effect, inject, input, signal, viewChild } from '@angular/core';
import { ThemeService } from '../../core/theme/theme.service';

/**
 * A short silent clip of the app in a glass frame (files in public/clips, made by scripts/clips.mts).
 * The still image is always there; the video is fetched only when the frame is on screen, in the size and theme shown.
 * Reduced motion or data saver: nothing plays until the visitor presses Play.
 */
@Component({
  selector: 'app-clip',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: `
    :host { display: block; }
    figure { margin: 0; display: flex; flex-direction: column; gap: 16px; }
    .stage { position: relative; }
    img { aspect-ratio: 8 / 5; object-fit: cover; }
    video { position: absolute; inset: 0; width: 100%; height: 100%; object-fit: cover; border-radius: clamp(14px, 1.8vw, 22px); opacity: 0; }
    video.on { opacity: 1; }
    button { position: absolute; right: 12px; bottom: 12px; display: grid; place-items: center; width: 44px; height: 44px; padding: 0; border: 1px solid var(--line); border-radius: 50%; background: var(--bg); color: var(--ink); cursor: pointer; }
    figcaption { text-align: center; text-wrap: balance; }
    @media (max-width: 767px) {
      .mk-frame { width: min(100%, 420px); margin-inline: auto; }
      img { aspect-ratio: 39 / 64; }
    }
  `,
  template: `
    <figure>
      <div class="lg mk-frame">
        <div class="stage">
          @for (t of themes; track t) {
            <picture>
              <source media="(max-width: 767px)" [attr.srcset]="file('phone', t) + '.webp'" />
              <img class="mk-shot {{ t }}" [src]="file('wide', t) + '.webp'" [alt]="alt()" width="1280" height="800" loading="lazy" decoding="async" />
            </picture>
          }
          @for (s of src(); track s) {
            <video #video aria-hidden="true" playsinline loop [muted]="true" [src]="s" [class.on]="shown() === s" (playing)="shown.set(s)" (error)="failed.set(true)"></video>
          }
          @if (ready() && !failed()) {
            <button type="button" [attr.aria-label]="wanted() ? 'Pause the clip' : 'Play the clip'" (click)="wanted.set(!wanted())">
              <svg width="18" height="18" viewBox="0 0 24 24" fill="currentColor" aria-hidden="true"><path [attr.d]="wanted() ? 'M6 4h4v16H6zM14 4h4v16h-4z' : 'M7 4l13 8-13 8z'" /></svg>
            </button>
          }
        </div>
      </div>
      <figcaption class="mut">{{ caption() }}</figcaption>
    </figure>
  `,
})
export class Clip {
  /** Clip base name in public/clips. */
  readonly name = input.required<string>();
  /** Alt text of the still image. */
  readonly alt = input.required<string>();
  /** What happens in the clip, in words. */
  readonly caption = input.required<string>();
  /** Both themes. */
  protected readonly themes = ['light', 'dark'] as const;
  /** True in the browser, once the page is up. */
  protected readonly ready = signal(false);
  /** Playing is wanted: the visitor's choice, or the default. */
  protected readonly wanted = signal(false);
  /** The clip whose first frame is on screen; until then the still image shows. */
  protected readonly shown = signal('');
  /** The file could not be played: keep the still image. */
  protected readonly failed = signal(false);
  /** The clip to load: none until it is both wanted and on screen. One item, so a new theme or size gets a new player. */
  protected readonly src = computed(() => (this.asked() && !this.failed() ? [this.file(this.size(), this.theme.theme()) + '.webm'] : []));
  /** The frame is on screen. */
  private readonly inView = signal(false);
  /** It was wanted and on screen at least once. */
  private readonly asked = signal(false);
  /** Which recording fits the window. */
  private readonly size = signal<'wide' | 'phone'>('wide');
  /** Light or dark. */
  private readonly theme = inject(ThemeService);
  /** The player. */
  private readonly video = viewChild<ElementRef<HTMLVideoElement>>('video');

  /** Watches the window and the scroll position; plays only while the clip can be seen. */
  constructor() {
    const host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
    const destroy = inject(DestroyRef);
    afterNextRender(() => {
      const phone = matchMedia('(max-width: 767px)');
      const resize = () => this.size.set(phone.matches ? 'phone' : 'wide');
      resize();
      phone.addEventListener('change', resize);
      const seen = new IntersectionObserver(([e]) => this.inView.set(e.isIntersecting), { threshold: 0.25 });
      seen.observe(host);
      destroy.onDestroy(() => {
        phone.removeEventListener('change', resize);
        seen.disconnect();
      });
      const saveData = (navigator as { connection?: { saveData?: boolean } }).connection?.saveData;
      this.wanted.set(!saveData && !matchMedia('(prefers-reduced-motion: reduce)').matches);
      this.ready.set(true);
    });
    effect(() => {
      const play = this.wanted() && this.inView();
      if (play) this.asked.set(true);
      const v = this.video()?.nativeElement;
      if (!v) return;
      if (!play) v.pause();
      // Refused by the browser (for example low power mode on a phone): show Play instead.
      else v.play().catch((e: Error) => e.name === 'NotAllowedError' && this.wanted.set(false));
    });
  }

  /**
   * File path without extension.
   * @param size Recording size.
   * @param theme Light or dark.
   */
  protected file(size: string, theme: string): string {
    return `/clips/${this.name()}-${size}-${theme}`;
  }
}
