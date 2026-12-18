import { DOCUMENT, Injectable, inject, signal } from '@angular/core';

export type Theme = 'light' | 'dark';

/** Key also read by the pre-paint script in index.html. */
export const THEME_KEY = 'pm.theme';

/** Personal light/dark switch. The pre-paint script already applied the saved choice; this keeps it in sync. */
@Injectable({ providedIn: 'root' })
export class ThemeService {
  private readonly root = inject(DOCUMENT).documentElement;
  readonly theme = signal<Theme>(this.root.classList.contains('dark') ? 'dark' : 'light');

  toggle(): void {
    this.set(this.theme() === 'dark' ? 'light' : 'dark');
  }

  set(theme: Theme): void {
    this.theme.set(theme);
    this.root.classList.toggle('dark', theme === 'dark');
    // shortcut: saved per browser only; moves to the user profile when Accounts (Task 2) has one.
    localStorage.setItem(THEME_KEY, theme);
  }
}
