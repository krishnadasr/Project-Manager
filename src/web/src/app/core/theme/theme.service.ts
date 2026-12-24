import { DOCUMENT, Injectable, inject, signal } from '@angular/core';

export type Theme = 'light' | 'dark';

/** Key also read by the pre-paint script in index.html. */
export const THEME_KEY = 'pm.theme';

/** Personal light/dark switch. The pre-paint script already applied the saved choice; this keeps it in sync. */
@Injectable({ providedIn: 'root' })
export class ThemeService {
  /** The <html> element; the "dark" class goes here. */
  private readonly root = inject(DOCUMENT).documentElement;
  /** Current theme (read from the class set before first paint). */
  readonly theme = signal<Theme>(this.root.classList.contains('dark') ? 'dark' : 'light');

  /** Switches between light and dark. */
  toggle(): void {
    this.set(this.theme() === 'dark' ? 'light' : 'dark');
  }

  /**
   * Applies a theme (cross-fade when allowed) and saves it.
   * @param theme Light or dark.
   */
  set(theme: Theme): void {
    const apply = () => this.show(theme);
    // Cross-fade the whole page (styles.scss sets the timing). Browsers without View Transitions, or with reduced motion, switch at once.
    const doc = this.root.ownerDocument;
    if (doc.startViewTransition && !matchMedia('(prefers-reduced-motion: reduce)').matches) doc.startViewTransition(apply);
    else apply();
    // shortcut: saved per browser only; moves to the user profile when Accounts (Task 2) has one.
    localStorage.setItem(THEME_KEY, theme);
  }

  /**
   * Applies a theme without saving it (the org's default).
   * @param theme Light or dark.
   */
  show(theme: Theme): void {
    this.theme.set(theme);
    this.root.classList.toggle('dark', theme === 'dark');
  }
}
