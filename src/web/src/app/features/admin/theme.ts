import { DOCUMENT, ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { problem } from '../../core/api/api';
import { AuthService } from '../../core/auth/auth.service';
import { GLASS_PRESETS } from '../../core/glass/glass.service';
import { Check, checks, colorsOf, Corners, DEFAULT_THEME, FONTS, fontFace, fontStack, isHex, ModeId, OrgTheme, PRESETS, PresetId, shown, suggest, ThemeColors, themeVars } from '../../core/theme/org-theme';
import { Button, Field } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { Toasts } from '../../shared/ui/toast';
import { AdminApi } from './admin.api';

const FIELDS: { id: keyof ThemeColors; label: string; hint: string }[] = [
  { id: 'primary', label: 'Primary colour', hint: 'Buttons and links' },
  { id: 'accent', label: 'Accent colour', hint: 'Progress and highlights' },
  { id: 'background', label: 'Background', hint: 'Behind the cards' },
  { id: 'text', label: 'Text colour', hint: 'Quiet text follows it' },
];
const MODES: { id: ModeId; label: string }[] = [
  { id: 'light', label: 'Light' },
  { id: 'dark', label: 'Dark' },
];

/** A row of the contrast table: one pair, both modes. */
interface Row {
  name: string;
  light: Check;
  dark: Check;
}

/** Admin console, Theme (canvas Theme, FR-18): default mode and glass, presets, and the org's own colours. Unreadable colours can't be saved. */
@Component({
  selector: 'app-theme-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Button, Field, Icon],
  styles: `
    section { padding: 16px; margin-bottom: 16px; display: grid; gap: 14px; }
    h2 { margin: 0; font-size: 15px; }
    .two { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 12px; }
    .presets { display: grid; grid-template-columns: repeat(auto-fill, minmax(160px, 1fr)); gap: 10px; }
    .preset { display: grid; gap: 8px; padding: 10px; border-radius: 12px; border: 1px solid var(--line); background: var(--field); color: var(--ink); font: inherit; font-size: 13px; text-align: left; cursor: pointer; }
    .preset[aria-checked='true'] { border-color: var(--pri); box-shadow: 0 0 0 1px var(--pri); }
    .sw { display: grid; grid-template-columns: 1fr 1fr; border-radius: 8px; overflow: hidden; border: 1px solid var(--line); }
    .sw span { display: flex; gap: 4px; padding: 10px 8px; background: var(--bg); }
    .sw i { width: 16px; height: 16px; border-radius: 50%; }
    .colour { display: grid; grid-template-columns: 40px minmax(0, 1fr); gap: 8px; }
    .colour input[type='color'] { width: 40px; height: 40px; padding: 3px; border: 1px solid var(--line); border-radius: var(--radius-field); background: var(--field); cursor: pointer; }
    .pass { color: var(--ok); }
    .fail { color: var(--block); font-weight: 600; }
    .fix { display: flex; align-items: center; gap: 10px; flex-wrap: wrap; }
    .fix i { width: 18px; height: 18px; border-radius: 5px; border: 1px solid var(--line); }
    .pv { display: grid; gap: 10px; justify-items: start; padding: 16px; border-radius: 12px; border: 1px solid var(--line); background: var(--bg); color: var(--ink); }
    .pv .b { padding: 8px 16px; border-radius: var(--pv-pill); background: var(--pri); color: var(--pri-ink); font-weight: 600; }
    .pv .p { padding: 4px 12px; border-radius: 999px; background: rgb(var(--card-rgb)); border: 1px solid var(--line); }
    .pv .c { width: 100%; box-sizing: border-box; padding: 12px; border-radius: var(--pv-card); background: rgb(var(--card-rgb)); border: 1px solid var(--line); display: grid; gap: 6px; }
    .pv .m { color: var(--mut); }
    .pv .l { color: var(--link); text-decoration: underline; }
    .pv .bar { height: 6px; border-radius: 3px; background: linear-gradient(90deg, var(--pri) 45%, var(--sand) 45% 70%, var(--track) 70%); }
    .logo { width: 40px; height: 40px; border-radius: 10px; border: 1px solid var(--line); object-fit: contain; }
    @media (max-width: 640px) { .two { grid-template-columns: minmax(0, 1fr); } }
  `,
  template: `
    <div class="page-head"><h1>Theme</h1></div>
    @if (theme(); as t) {
      <section class="box" aria-labelledby="mode">
        <h2 id="mode">Mode</h2>
        <div class="mut small">People switch light or dark for themselves in the top bar. This is what they see until they do.</div>
        <div class="seg glass" role="radiogroup" aria-labelledby="mode" style="width:max-content">
          @for (m of modeDefaults; track m.id) { <button type="button" role="radio" [attr.aria-checked]="t.mode === m.id" (click)="patch({ mode: m.id })">{{ m.label }}</button> }
        </div>
      </section>

      <section class="box" aria-labelledby="glass">
        <h2 id="glass">Glass strength</h2>
        <div class="mut small">0 is solid and fastest, 100 the strongest blur and sheen. Anyone can set their own level in Profile, Appearance; theirs wins.</div>
        <div class="seg glass" role="radiogroup" aria-labelledby="glass" style="width:max-content;max-width:100%;flex-wrap:wrap">
          @for (g of glassPresets; track g.name) {
            <button type="button" role="radio" [attr.aria-checked]="t.glassCards === g.cards && t.glassButtons === g.buttons" (click)="patch({ glassCards: g.cards, glassButtons: g.buttons })">{{ g.name }}</button>
          }
        </div>
        <div class="two">
          <label class="label"><span>Cards <b class="num">{{ t.glassCards }}</b></span><input type="range" min="0" max="100" step="5" [value]="t.glassCards" (input)="patch({ glassCards: +$any($event.target).value })" /></label>
          <label class="label"><span>Buttons <b class="num">{{ t.glassButtons }}</b></span><input type="range" min="0" max="100" step="5" [value]="t.glassButtons" (input)="patch({ glassButtons: +$any($event.target).value })" /></label>
        </div>
      </section>

      <section class="box" aria-labelledby="presets">
        <h2 id="presets">Presets</h2>
        <div class="mut small">Use one as it is, or start your own theme from it.</div>
        <div class="presets" role="radiogroup" aria-labelledby="presets">
          @for (p of presets; track p.id) {
            <button type="button" class="preset" role="radio" [attr.aria-checked]="t.preset === p.id" (click)="pick(p.id)">
              <span class="sw" aria-hidden="true">
                @for (m of modes; track m.id) { <span [style.--bg]="p[m.id].background"><i [style.background]="p[m.id].primary"></i><i [style.background]="p[m.id].accent"></i></span> }
              </span>
              <span>{{ p.name }}@if (p.id === 'midnight') {<span class="mut"> · default</span>}</span>
            </button>
          }
        </div>
        @if (t.preset !== 'custom') {
          <div class="row-wrap">
            <button appButton type="button" [disabled]="!canCustomize()" (click)="customize()">Start a custom theme from this preset</button>
            @if (!canCustomize()) { <span class="mut small">Your own colours, font and corners are part of the Business plan.</span> }
          </div>
        }
      </section>

      @if (t.preset === 'custom') {
        <section class="box" aria-labelledby="custom">
          <div class="row-wrap">
            <h2 id="custom" class="grow">Custom theme <span class="mut small">Business plan, open to everyone during the beta</span></h2>
            <div class="seg glass" role="radiogroup" aria-label="Editing">
              @for (m of modes; track m.id) { <button type="button" role="radio" [attr.aria-checked]="editing() === m.id" (click)="editing.set(m.id)">{{ m.label }}</button> }
            </div>
          </div>
          <div class="two">
            @for (f of fields; track f.id) {
              <div class="label"><label [attr.for]="'c-' + f.id">{{ f.label }} ({{ editing() }})</label>
                <span class="colour">
                  <input type="color" [attr.aria-label]="'Pick the ' + f.label.toLowerCase()" [value]="colors()[f.id]" (input)="color(f.id, $any($event.target).value)" />
                  <input appField [id]="'c-' + f.id" maxlength="7" spellcheck="false" [value]="colors()[f.id]" (change)="color(f.id, $any($event.target).value.trim())" />
                </span>
                <span class="small mut">{{ f.hint }}</span></div>
            }
            <label class="label">Corner style
              <select appField (change)="patch({ corners: $any($event.target).value })">@for (c of corners; track c.id) { <option [value]="c.id" [selected]="c.id === t.corners">{{ c.label }}</option> }</select>
            </label>
            <label class="label">Font
              <select appField (change)="patch({ font: $any($event.target).value })">@for (f of fonts; track f.id) { <option [value]="f.id" [selected]="f.id === t.font">{{ f.name }}</option> }</select>
            </label>
          </div>
          <div class="row-wrap">
            @if (hasLogo()) { <img class="logo" alt="Current logo" [src]="'/api/org/logo?v=' + version()" /> }
            <input #file type="file" accept="image/png,image/jpeg,image/webp" hidden (change)="logo(file.files?.[0] ?? null); file.value = ''" />
            <button appButton type="button" [disabled]="busy()" (click)="file.click()">{{ hasLogo() ? 'Change logo' : 'Upload logo' }}</button>
            <label class="row-wrap small">Start again from
              <select appField style="width:auto" (change)="restart($any($event.target).value); $any($event.target).value = ''">
                <option value="">Choose a preset</option>
                @for (p of presets; track p.id) { <option [value]="p.id">{{ p.name }}</option> }
              </select>
            </label>
          </div>
        </section>

        <section class="box" aria-labelledby="contrast">
          <h2 id="contrast">Contrast check (WCAG 2.2 AA)</h2>
          <div style="overflow-x:auto">
            <table class="table">
              <thead><tr><th scope="col">Check</th><th scope="col">Light</th><th scope="col">Dark</th></tr></thead>
              <tbody>
                @for (r of rows(); track r.name) {
                  <tr><td>{{ r.name }}</td>
                    @for (m of modes; track m.id) {
                      <td class="num" [attr.data-label]="m.label"><span [class]="r[m.id].ratio >= r[m.id].needs ? 'pass' : 'fail'">{{ shown(r[m.id].ratio) }}:1 {{ r[m.id].ratio >= r[m.id].needs ? 'pass' : 'fails, needs ' + r[m.id].needs + ':1' }}</span></td>
                    }
                  </tr>
                }
              </tbody>
            </table>
          </div>
          @if (fixes().length) {
            <div class="alert stack" role="alert" style="gap:8px">
              <b>Save is blocked while a check fails.</b>
              @for (x of fixes(); track x.mode + x.field) {
                <div class="fix"><span>{{ x.text }}</span>
                  @if (x.shade) { <span class="fix"><i [style.background]="x.shade" aria-hidden="true"></i>Nearest that passes: <b class="num">{{ x.shade }}</b></span><button appButton type="button" (click)="use(x.mode, x.field, x.shade)">Use it</button> }
                  @else { <span>No shade of this colour passes with the other colours. Change the background first.</span> }
                </div>
              }
            </div>
          }
        </section>
      }

      <section class="box" aria-labelledby="preview">
        <h2 id="preview">Live preview</h2>
        <div class="two">
          @for (m of modes; track m.id) {
            <div class="pv" [style]="preview()[m.id]" role="img" [attr.aria-label]="'Preview, ' + m.id">
              <b>{{ m.label }}</b>
              <span class="b">Primary button</span>
              <span class="p">Blocked 3</span>
              <span class="c"><span class="m small">PMS-142</span><span>Board card with a <span class="l">link</span></span><span class="bar"></span></span>
            </div>
          }
        </div>
      </section>

      @if (error()) { <div class="alert" role="alert" style="margin-bottom:12px">{{ error() }}</div> }
      <div class="row-wrap" style="justify-content:flex-end;margin-bottom:16px">
        <span class="mut small grow"><app-icon name="workload" [size]="14" /> Only the Owner and Org Admins change this. Everyone sees it.</span>
        <button appButton type="button" [disabled]="busy() || !changed()" (click)="cancel()">Cancel</button>
        <button appButton="primary" type="button" [disabled]="busy() || !changed() || fixes().length > 0" (click)="save(t)">Save theme</button>
      </div>
    } @else if (error()) {
      <div class="alert" role="alert">{{ error() }}</div>
    } @else {
      <div class="mut">Loading…</div>
    }
  `,
})
export class ThemePage {
  private readonly api = inject(AdminApi);
  private readonly auth = inject(AuthService);
  private readonly toasts = inject(Toasts);
  private readonly doc = inject(DOCUMENT);
  protected readonly modeDefaults = [
    { id: 'Light', label: 'Light' },
    { id: 'Dark', label: 'Dark' },
    { id: 'System', label: 'System (default)' },
  ] as const;
  protected readonly glassPresets = GLASS_PRESETS;
  protected readonly presets = PRESETS;
  protected readonly modes = MODES;
  protected readonly fields = FIELDS;
  protected readonly fonts = FONTS;
  protected readonly corners: { id: Corners; label: string }[] = [
    { id: 'Square', label: 'Square' },
    { id: 'Standard', label: 'Rounded' },
    { id: 'Round', label: 'Extra round' },
  ];
  protected readonly shown = shown;
  /** The theme being edited; null while loading. */
  protected readonly theme = signal<OrgTheme | null>(null);
  /** The saved one. */
  private readonly saved = signal<OrgTheme>(DEFAULT_THEME);
  protected readonly changed = computed(() => JSON.stringify(this.theme()) !== JSON.stringify(this.saved()));
  protected readonly canCustomize = signal(false);
  /** Mode whose colours are being edited. */
  protected readonly editing = signal<ModeId>('light');
  protected readonly colors = computed(() => colorsOf(this.theme() ?? DEFAULT_THEME, this.editing()));
  protected readonly hasLogo = computed(() => !!this.auth.me()?.orgLogo);
  protected readonly version = signal(Date.now());
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly rows = computed<Row[]>(() => {
    const t = this.theme();
    if (t?.preset !== 'custom') return [];
    const dark = checks(colorsOf(t, 'dark'), 'dark');
    return checks(colorsOf(t, 'light'), 'light').map((light, i) => ({ name: light.name, light, dark: dark[i] }));
  });

  /** Failing colours, one line each, with a shade that passes. */
  protected readonly fixes = computed(() =>
    MODES.flatMap(({ id: mode }) => {
      const failing = this.rows().map((r) => r[mode]).filter((c) => c.ratio < c.needs && c.field);
      return FIELDS.filter((f) => failing.some((c) => c.field === f.id)).map((f) => {
        const worst = failing.filter((c) => c.field === f.id).sort((a, b) => a.ratio - b.ratio)[0];
        return { mode, field: f.id, text: `${worst.name} (${mode}) is ${shown(worst.ratio)}:1 and needs ${worst.needs}:1.`, shade: suggest(colorsOf(this.theme()!, mode), mode, f.id) };
      });
    }),
  );

  protected readonly preview = computed(() => {
    const t = this.theme() ?? DEFAULT_THEME;
    const [card, pill] = t.corners === 'Square' ? ['6px', '8px'] : [t.corners === 'Round' ? '26px' : '18px', '999px'];
    // The light card colour is a base token, so a light preview on a dark page has to name it.
    const css = (mode: ModeId) => ({ '--card-rgb': '255 255 255', ...themeVars(colorsOf(t, mode), mode), '--pv-card': card, '--pv-pill': pill, 'font-family': fontStack(t.font) });
    return { light: css('light'), dark: css('dark') };
  });

  /** Loads the theme; keeps the font of the preview available while it is only being tried. */
  constructor() {
    this.api.theme().then(
      (r) => {
        this.canCustomize.set(r.canCustomize);
        this.saved.set(r.theme);
        this.theme.set(r.theme);
      },
      (e: unknown) => this.error.set(problem(e).title),
    );
    const face = this.doc.createElement('style');
    effect((onCleanup) => {
      face.textContent = fontFace(this.theme()?.font ?? 'System');
      this.doc.head.appendChild(face);
      onCleanup(() => face.remove());
    });
  }

  /**
   * Changes the theme being edited.
   * @param change The changed fields.
   */
  protected patch(change: Partial<OrgTheme>): void {
    this.theme.update((t) => t && { ...t, ...change });
  }

  /**
   * Uses a preset as it is.
   * @param preset The preset.
   */
  protected pick(preset: PresetId): void {
    this.patch({ preset, light: null, dark: null, corners: 'Standard', font: 'System' });
  }

  /** Copies the chosen preset into a custom theme. */
  protected customize(): void {
    this.restart(this.theme()!.preset);
  }

  /**
   * Fills the custom theme with a preset's colours.
   * @param id The preset.
   */
  protected restart(id: string): void {
    const p = PRESETS.find((x) => x.id === id);
    if (p) this.patch({ preset: 'custom', light: p.light, dark: p.dark });
  }

  /**
   * Sets one colour of the mode being edited; ignores text that is no colour.
   * @param field The colour.
   * @param value #rrggbb.
   */
  protected color(field: keyof ThemeColors, value: string): void {
    if (isHex(value)) this.use(this.editing(), field, value.toLowerCase());
    else this.error.set('Write colours like #1b2f5c.');
  }

  /**
   * Sets one colour.
   * @param mode Light or dark.
   * @param field The colour.
   * @param value #rrggbb.
   */
  protected use(mode: ModeId, field: keyof ThemeColors, value: string): void {
    this.error.set(null);
    this.patch({ [mode]: { ...colorsOf(this.theme()!, mode), [field]: value } });
  }

  /** Back to the saved theme. */
  protected cancel(): void {
    this.error.set(null);
    this.theme.set(this.saved());
  }

  /**
   * Saves the theme; it shows at once here, and for everyone else on their next load.
   * @param t The theme.
   */
  protected save(t: OrgTheme): Promise<void> {
    return this.run(async () => {
      await this.api.saveTheme(t);
      this.saved.set(t);
      await this.auth.load();
      this.toasts.show('Theme saved.');
    });
  }

  /**
   * Uploads a logo; it is saved right away.
   * @param file The image.
   */
  protected logo(file: File | null): Promise<void> {
    return this.run(async () => {
      if (!file) return;
      await this.api.saveLogo(file);
      this.version.set(Date.now());
      await this.auth.load();
    });
  }

  private async run(work: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await work();
    } catch (e) {
      this.error.set(problem(e).title);
    } finally {
      this.busy.set(false);
    }
  }
}
