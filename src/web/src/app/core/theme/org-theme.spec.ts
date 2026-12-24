import { TestBed } from '@angular/core/testing';
import { GLASS_KEYS, GlassService } from '../glass/glass.service';
import { checks, contrast, DEFAULT_THEME, OrgTheme, PRESETS, shown, suggest, themeCss } from './org-theme';
import { OrgThemeService } from './org-theme.service';
import { ThemeService } from './theme.service';

describe('org theme', () => {
  const light = PRESETS[0].light;
  const failing = (c: typeof light) => checks(c, 'light').filter((k) => k.ratio < k.needs);

  it('measures contrast the WCAG way', () => {
    expect(shown(contrast('#1B2F5C', '#FAF6EF'))).toBe('12.12');
    expect(shown(contrast('#C9A36B', '#FAF6EF'))).toBe('2.18');
    expect(shown(contrast('#9DB8E6', '#0A0A0B'))).toBe('9.83');
  });

  it('lets navy on cream through and stops sand on cream with a shade that passes', () => {
    expect(failing(light)).toEqual([]);
    const sand = { ...light, accent: '#c9a36b' };
    expect(failing(sand).map((k) => k.name)).toContain('Accent colour on background');
    const shade = suggest(sand, 'light', 'accent')!;
    expect(failing({ ...sand, accent: shade })).toEqual([]);
    // Nearest: it only just passes.
    expect(contrast(shade, sand.background)).toBeLessThan(3.1);
  });

  it('ships only presets that pass in both modes', () => {
    for (const p of PRESETS) for (const mode of ['light', 'dark'] as const) expect(checks(p[mode], mode).every((k) => k.ratio >= k.needs), `${p.id} ${mode}`).toBe(true);
  });

  it('applies the org look and keeps a personal choice on top', () => {
    localStorage.clear();
    localStorage.setItem(GLASS_KEYS.cards, '80');
    const theme = TestBed.inject(ThemeService);
    const org: OrgTheme = { ...DEFAULT_THEME, preset: 'custom', light, dark: PRESETS[0].dark, mode: 'Dark', glassCards: 10, glassButtons: 0, font: 'Manrope' };
    const look = TestBed.inject(OrgThemeService);
    look.apply(org);
    expect(document.getElementById('org-theme')!.textContent).toBe(themeCss(org));
    expect(themeCss(org)).toContain('/fonts/manrope.woff2');
    expect(theme.theme()).toBe('dark');
    const glass = TestBed.inject(GlassService);
    expect([glass.cards(), glass.buttons()]).toEqual([80, 0]);
    glass.reset();
    expect(glass.cards()).toBe(10);

    theme.set('light');
    look.apply(null);
    expect(theme.theme()).toBe('light');
    expect(document.getElementById('org-theme')!.textContent).toBe('');
  });
});
