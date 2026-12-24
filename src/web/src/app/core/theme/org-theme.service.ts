import { DOCUMENT, Injectable, inject } from '@angular/core';
import { GlassService } from '../glass/glass.service';
import { DEFAULT_THEME, ORG_THEME_KEY, OrgTheme, themeCss } from './org-theme';
import { THEME_KEY, ThemeService } from './theme.service';

/** The org's look (FR-18). Apart from ThemeService because the prerendered public pages use that one, and they have no browser and no org. */
@Injectable({ providedIn: 'root' })
export class OrgThemeService {
  private readonly doc = inject(DOCUMENT);
  private readonly glass = inject(GlassService);
  private readonly theme = inject(ThemeService);

  /**
   * Applies the org's look and keeps it for the next page load, where the pre-paint script draws it before the first frame.
   * A person's own light/dark choice and glass levels still win.
   * @param theme The org's theme; null = the built-in look.
   */
  apply(theme: OrgTheme | null | undefined): void {
    const t = theme ?? DEFAULT_THEME;
    const css = themeCss(t);
    localStorage.setItem(ORG_THEME_KEY, JSON.stringify({ css, mode: t.mode.toLowerCase(), cards: t.glassCards, buttons: t.glassButtons }));
    let style = this.doc.getElementById('org-theme');
    if (css && !style) {
      style = this.doc.head.appendChild(this.doc.createElement('style'));
      style.id = 'org-theme';
    }
    if (style && style.textContent !== css) style.textContent = css;
    this.glass.setDefaults(t.glassCards, t.glassButtons);
    if (!localStorage.getItem(THEME_KEY)) {
      this.theme.show(t.mode === 'Dark' || (t.mode === 'System' && matchMedia('(prefers-color-scheme: dark)').matches) ? 'dark' : 'light');
    }
  }
}
