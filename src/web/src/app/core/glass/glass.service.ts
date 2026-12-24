import { DOCUMENT, Injectable, inject, signal } from '@angular/core';

export type GlassKind = 'cards' | 'buttons';

/** Keys and defaults also read by the pre-paint script in index.html. */
export const GLASS_KEYS: Record<GlassKind, string> = { cards: 'pm.glass.cards', buttons: 'pm.glass.buttons' };
/** Default glass levels (cards 60, buttons 40). */
export const GLASS_DEFAULTS: Record<GlassKind, number> = { cards: 60, buttons: 40 };
/** CSS variable each glass level is written to. */
const VARS: Record<GlassKind, string> = { cards: '--gc', buttons: '--gbn' };

/** Named presets shown on Profile > Appearance. */
export const GLASS_PRESETS: { name: string; cards: number; buttons: number }[] = [
  { name: 'Off', cards: 0, buttons: 0 },
  { name: 'Subtle', cards: 30, buttons: 20 },
  { name: 'Standard', cards: 60, buttons: 40 },
  { name: 'Strong', cards: 90, buttons: 70 },
];

/**
 * Level 0–100 → the 0–1 value `_glass.scss` derives every glass value from. Reduced transparency forces 0.
 * @param level Glass level 0–100.
 * @param reduced True when the user prefers reduced transparency.
 */
export function glassValue(level: number, reduced: boolean): number {
  return reduced ? 0 : Math.min(100, Math.max(0, Math.round(level))) / 100;
}

/**
 * Saved level for a glass kind (default when missing or invalid).
 * @param kind Cards or buttons.
 */
function read(kind: GlassKind): number {
  const n = parseInt(localStorage.getItem(GLASS_KEYS[kind]) ?? '', 10);
  return isNaN(n) ? GLASS_DEFAULTS[kind] : Math.min(100, Math.max(0, n));
}

/** Personal glass strength (FR-18.2). shortcut: saved per browser; moves to the profile with the theme. */
@Injectable({ providedIn: 'root' })
export class GlassService {
  /** The <html> element, where the CSS variables live. */
  private readonly root = inject(DOCUMENT).documentElement;
  /** True when the OS asks for reduced transparency (glass forced off). */
  readonly reduced = matchMedia('(prefers-reduced-transparency: reduce)').matches;
  /** Card glass level 0–100. */
  readonly cards = signal(read('cards'));
  /** Button glass level 0–100. */
  readonly buttons = signal(read('buttons'));

  /** The org's levels (FR-18.2): used until the person sets their own. */
  private defaults = GLASS_DEFAULTS;

  /**
   * Takes the org's default levels.
   * @param cards Card level 0-100.
   * @param buttons Button level 0-100.
   */
  setDefaults(cards: number, buttons: number): void {
    this.defaults = { cards, buttons };
    for (const kind of ['cards', 'buttons'] as const) {
      if (localStorage.getItem(GLASS_KEYS[kind]) === null) this.show(kind, this.defaults[kind]);
    }
  }

  /**
   * Sets, applies and saves one glass level.
   * @param kind Cards or buttons.
   * @param level Level 0–100.
   */
  set(kind: GlassKind, level: number): void {
    const v = Math.min(100, Math.max(0, Math.round(level)));
    localStorage.setItem(GLASS_KEYS[kind], String(v));
    this.show(kind, v);
  }

  /**
   * Applies a level without saving it.
   * @param kind Cards or buttons.
   * @param level Level 0-100.
   */
  private show(kind: GlassKind, level: number): void {
    this[kind].set(level);
    this.root.style.setProperty(VARS[kind], String(glassValue(level, this.reduced)));
  }

  /**
   * Sets both glass levels at once.
   * @param cards Card level 0–100.
   * @param buttons Button level 0–100.
   */
  preset(cards: number, buttons: number): void {
    this.set('cards', cards);
    this.set('buttons', buttons);
  }

  /** Back to the org's levels: forgets the personal ones. */
  reset(): void {
    for (const kind of ['cards', 'buttons'] as const) {
      localStorage.removeItem(GLASS_KEYS[kind]);
      this.show(kind, this.defaults[kind]);
    }
  }
}
