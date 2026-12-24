import { GLASS_DEFAULTS } from '../glass/glass.service';

/** The four colours an org chooses per mode (#rrggbb); the rest is derived in {@link themeVars}. */
export interface ThemeColors {
  primary: string;
  accent: string;
  background: string;
  text: string;
}
export type PresetId = 'midnight' | 'forest' | 'slate' | 'plum' | 'graphite' | 'custom';
export type Corners = 'Square' | 'Standard' | 'Round';
export type FontId = 'System' | 'Inter' | 'Manrope' | 'SourceSans';

/** An org's look (FR-18), as the API stores it. */
export interface OrgTheme {
  preset: PresetId;
  mode: 'Light' | 'Dark' | 'System';
  glassCards: number;
  glassButtons: number;
  /** Custom theme only. */
  light: ThemeColors | null;
  dark: ThemeColors | null;
  corners: Corners;
  font: FontId;
}

/** What the pre-paint script in index.html reads from localStorage. */
export const ORG_THEME_KEY = 'pm.org';

/** Presets (canvas Theme). The first is the built-in look: styles/_tokens.scss draws it, its colours here only start a custom theme and the preview. */
export const PRESETS: { id: Exclude<PresetId, 'custom'>; name: string; light: ThemeColors; dark: ThemeColors }[] = [
  {
    id: 'midnight',
    name: 'Midnight Navy + Warm Sand',
    // The sand of the built-in light theme only decorates; as an accent it needs its darker text shade.
    light: { primary: '#1b2f5c', accent: '#7a5c2e', background: '#faf6ef', text: '#0f1b33' },
    dark: { primary: '#9db8e6', accent: '#e6c99a', background: '#0a0a0b', text: '#ededef' },
  },
  {
    id: 'forest',
    name: 'Forest + Copper',
    light: { primary: '#1f5136', accent: '#9a5b2c', background: '#f5f7f2', text: '#14261c' },
    dark: { primary: '#8fd0aa', accent: '#e0a67a', background: '#0a0c0b', text: '#ecefec' },
  },
  {
    id: 'slate',
    name: 'Slate + Sky',
    light: { primary: '#1f5f8b', accent: '#5b6b80', background: '#f5f7fa', text: '#17202c' },
    dark: { primary: '#8cc5ec', accent: '#aab8ca', background: '#0a0b0d', text: '#ebeef2' },
  },
  {
    id: 'plum',
    name: 'Plum + Rose',
    light: { primary: '#6b2358', accent: '#b0456f', background: '#faf5f8', text: '#2a1426' },
    dark: { primary: '#dfa3cf', accent: '#f09ab5', background: '#0c0a0c', text: '#f0ebef' },
  },
  {
    id: 'graphite',
    name: 'Graphite + Amber',
    light: { primary: '#3a3835', accent: '#96600a', background: '#f7f6f4', text: '#1c1b19' },
    dark: { primary: '#d6d2ca', accent: '#edbe62', background: '#0b0b0a', text: '#efeeec' },
  },
];

/** Self-hosted fonts (public/fonts, SIL Open Font License). Only the chosen one is ever downloaded. */
export const FONTS: { id: FontId; name: string; file?: string; weights?: string }[] = [
  { id: 'System', name: 'System font' },
  { id: 'Inter', name: 'Inter', file: 'inter', weights: '100 900' },
  { id: 'Manrope', name: 'Manrope', file: 'manrope', weights: '200 800' },
  { id: 'SourceSans', name: 'Source Sans 3', file: 'source-sans-3', weights: '200 900' },
];

const RADII: Record<Corners, string> = {
  Square: '--radius-card:6px;--radius-chrome:8px;--radius-field:4px;--radius-menu:6px;--radius-pill:8px;',
  Standard: '',
  Round: '--radius-card:26px;--radius-chrome:28px;--radius-field:14px;--radius-menu:20px;',
};

/** --ok, --risk, --block and --late of styles/_tokens.scss. Orgs don't change them, so their background has to suit them. */
const STATUS = { light: ['#15803d', '#b45309', '#b91c1c', '#be123c'], dark: ['#4ade80', '#fbbf24', '#f87171', '#fb7185'] };

type Rgb = number[];
export type ModeId = 'light' | 'dark';

const WHITE: Rgb = [255, 255, 255];
const INK: Rgb = [10, 10, 11];

const rgb = (hex: string): Rgb => [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16));
const hex = (c: Rgb): string => '#' + c.map((v) => Math.round(v).toString(16).padStart(2, '0')).join('');
const mix = (a: Rgb, b: Rgb, share: number): Rgb => a.map((v, i) => Math.round(v + (b[i] - v) * share));

function luminance(c: Rgb): number {
  const [r, g, b] = c.map((v) => (v / 255 <= 0.04045 ? v / 255 / 12.92 : ((v / 255 + 0.055) / 1.055) ** 2.4));
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
}

function ratio(a: Rgb, b: Rgb): number {
  const [x, y] = [luminance(a), luminance(b)];
  return (Math.max(x, y) + 0.05) / (Math.min(x, y) + 0.05);
}

/**
 * WCAG contrast ratio, 1 to 21.
 * @param a #rrggbb.
 * @param b #rrggbb.
 */
export const contrast = (a: string, b: string): number => ratio(rgb(a), rgb(b));

/**
 * Two decimals, rounded down: 4.499 must not read as a passing 4.5.
 * @param n The ratio.
 */
export const shown = (n: number): string => (Math.floor(n * 100) / 100).toFixed(2);

export const isHex = (s: string): boolean => /^#[0-9a-f]{6}$/i.test(s);

/** Cards are white in light mode and a step lighter than the page in dark mode. */
const cardOf = (c: ThemeColors, mode: ModeId): Rgb => (mode === 'light' ? WHITE : mix(rgb(c.background), WHITE, 0.05));

/** One line of the contrast check. */
export interface Check {
  name: string;
  /** The colour to change when it fails; null = picked to pass, nothing to change. */
  field: keyof ThemeColors | null;
  ratio: number;
  needs: number;
}

/**
 * Every pair a theme is held to (WCAG 2.2 AA): 4.5:1 for text, 3:1 for parts of the interface. The server refuses the same ones (ThemeRules.cs).
 * @param c The colours of one mode.
 * @param mode Light or dark.
 */
export function checks(c: ThemeColors, mode: ModeId): Check[] {
  const [bg, card] = [rgb(c.background), cardOf(c, mode)];
  const on = (color: string) => [ratio(rgb(color), bg), ratio(rgb(color), card)];
  const [text, primary, accent] = [on(c.text), on(c.primary), on(c.accent)];
  const status = STATUS[mode].map(on);
  return [
    { name: 'Text on background', field: 'text', ratio: text[0], needs: 4.5 },
    { name: 'Text on cards', field: 'text', ratio: text[1], needs: 4.5 },
    { name: 'Primary colour on background (links)', field: 'primary', ratio: primary[0], needs: 4.5 },
    { name: 'Primary colour on cards (links)', field: 'primary', ratio: primary[1], needs: 4.5 },
    { name: 'Primary button text', field: null, ratio: ratio(onPrimary(c), rgb(c.primary)), needs: 4.5 },
    { name: 'Accent colour on background', field: 'accent', ratio: accent[0], needs: 3 },
    { name: 'Accent colour on cards', field: 'accent', ratio: accent[1], needs: 3 },
    { name: 'Status colours on background and cards', field: 'background', ratio: Math.min(...status.flat()), needs: 4.5 },
  ];
}

/** Button text: white or near-black, whichever reads better. One of the two always passes. */
const onPrimary = (c: ThemeColors): Rgb => (ratio(WHITE, rgb(c.primary)) >= ratio(INK, rgb(c.primary)) ? WHITE : INK);

/**
 * The nearest shade of a colour that passes: the same hue, moved step by step towards black and white.
 * @param c The colours of one mode.
 * @param mode Light or dark.
 * @param field The colour to change.
 */
export function suggest(c: ThemeColors, mode: ModeId, field: keyof ThemeColors): string | null {
  const from = rgb(c[field]);
  for (let step = 1; step <= 200; step++) {
    for (const to of [INK, WHITE]) {
      const shade = hex(mix(from, to, step / 200));
      if (checks({ ...c, [field]: shade }, mode).every((k) => k.field !== field || k.ratio >= k.needs)) return shade;
    }
  }
  return null;
}

/**
 * The colours a theme shows: its own, or its preset's.
 * @param t The theme.
 * @param mode Light or dark.
 */
export function colorsOf(t: Pick<OrgTheme, 'preset' | 'light' | 'dark'>, mode: ModeId): ThemeColors {
  return t[mode] ?? (PRESETS.find((p) => p.id === t.preset) ?? PRESETS[0])[mode];
}

/**
 * Tokens for one mode, named as in styles/_tokens.scss.
 * @param c The four colours.
 * @param mode Light or dark.
 */
export function themeVars(c: ThemeColors, mode: ModeId): Record<string, string> {
  const dark = mode === 'dark';
  const [pri, accent, bg, text, card] = [rgb(c.primary), rgb(c.accent), rgb(c.background), rgb(c.text), cardOf(c, mode)];
  const reads = (x: Rgb, n: number) => ratio(x, bg) >= n && ratio(x, card) >= n;
  const a = (x: Rgb, alpha: number) => `rgb(${x.join(' ')} / ${alpha})`;
  // Quiet text: as soft as it can be and still pass.
  const mut = [0.35, 0.3, 0.25, 0.2, 0.15, 0.1, 0.05].map((s) => mix(text, bg, s)).find((x) => reads(x, 4.6)) ?? text;
  // The accent may be a 3:1 colour; as small text it takes the nearest shade that passes for text.
  let label = accent;
  for (let s = 0.05; s <= 1 && !reads(label, 4.5); s += 0.05) label = mix(accent, text, s);
  const lift = (share: number) => mix(bg, WHITE, share).join(' ');
  return {
    '--bg': hex(bg),
    '--ink': hex(text),
    '--mut': hex(mut),
    '--line': a(text, dark ? 0.08 : 0.16),
    '--pri': hex(pri),
    '--pri-ink': hex(onPrimary(c)),
    '--pri-soft': a(pri, dark ? 0.1 : 0.08),
    '--link': hex(pri),
    '--watch': hex(pri),
    '--sub': dark ? a(WHITE, 0.04) : a(pri, 0.05),
    '--track': a(text, 0.08),
    '--sand': hex(accent),
    '--sand-ink': hex(label),
    '--glow': a(accent, dark ? 0.14 : 0.18),
    '--rim2': a(accent, dark ? 0.26 : 0.45),
    '--spot': a(pri, dark ? 0.14 : 0.16),
    '--blob1': hex(mix(bg, pri, dark ? 0.3 : 0.35)),
    '--blob2': hex(mix(bg, accent, 0.35)),
    '--blob3': hex(mix(bg, pri, dark ? 0.08 : 0.18)),
    ...(dark ? { '--card-rgb': card.join(' '), '--glass-rgb': lift(0.06), '--clear-rgb': lift(0.08), '--btn-rgb': lift(0.075) } : {}),
  };
}

/**
 * The @font-face of a chosen font; empty for the system font.
 * @param id The font.
 */
export function fontFace(id: FontId): string {
  const f = FONTS.find((x) => x.id === id);
  // "fallback": shown at once when cached; on a slow first visit the system font stays instead of jumping late.
  return f?.file ? `@font-face{font-family:'${f.name}';src:url('/fonts/${f.file}.woff2') format('woff2');font-weight:${f.weights};font-display:fallback}` : '';
}

/**
 * The font-family value of a font.
 * @param id The font.
 */
export function fontStack(id: FontId): string {
  const f = FONTS.find((x) => x.id === id);
  return f?.file ? `'${f.name}', system-ui, -apple-system, 'Segoe UI', sans-serif` : 'var(--font)';
}

/**
 * The style sheet of a theme; empty for the built-in look.
 * @param t The theme.
 */
export function themeCss(t: OrgTheme): string {
  if (t.preset === 'midnight') return '';
  const block = (mode: ModeId) => Object.entries(themeVars(colorsOf(t, mode), mode)).map(([k, v]) => `${k}:${v};`).join('');
  const font = t.font === 'System' ? '' : `--font:${fontStack(t.font)};`;
  // html:root / html:root.dark outrank :root / :root.dark in the style sheet, wherever this lands in the head.
  return `${fontFace(t.font)}html:root{${block('light')}${RADII[t.corners]}${font}}html:root.dark{${block('dark')}}`;
}

/** The built-in theme, for orgs that never chose one. */
export const DEFAULT_THEME: OrgTheme = {
  preset: 'midnight', mode: 'System', glassCards: GLASS_DEFAULTS.cards, glassButtons: GLASS_DEFAULTS.buttons, light: null, dark: null, corners: 'Standard', font: 'System',
};
