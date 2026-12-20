import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { AuthService } from '../../core/auth/auth.service';
import { GLASS_PRESETS, GlassKind, GlassService } from '../../core/glass/glass.service';
import { Theme, ThemeService } from '../../core/theme/theme.service';
import { Button } from '../../shared/ui/button';
import { NotificationPrefsCard } from '../notifications/notification-prefs';
import { YourData } from './your-data';

/** Profile > Appearance (FR-18.1, FR-18.2 personal override) and Your data (export, delete). Other profile sections come later. */
@Component({
  selector: 'app-profile',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Button, NotificationPrefsCard, YourData],
  styles: `
    .grid { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 16px; align-items: start; }
    .sec { padding: 16px; display: flex; flex-direction: column; gap: 14px; }
    h2 { margin: 0; font-size: 15px; }
    .slider { display: grid; grid-template-columns: 1fr auto; gap: 4px 12px; align-items: center; }
    .slider input { grid-column: 1 / -1; width: 100%; accent-color: var(--pri); }
    @media (max-width: 760px) { .grid { grid-template-columns: minmax(0, 1fr); } }
  `,
  template: `
    <div class="page-head"><h1>Profile and preferences</h1></div>
    <div class="grid">
      <section class="box sec" aria-labelledby="appearance">
        <h2 id="appearance">Appearance</h2>
        <div class="stack" style="gap:6px">
          <span class="mut small" id="theme-label">Theme</span>
          <div class="seg glass" role="radiogroup" aria-labelledby="theme-label" style="align-self:start">
            @for (t of themes; track t.id) {
              <button type="button" role="radio" [attr.aria-checked]="theme.theme() === t.id" (click)="theme.set(t.id)">{{ t.label }}</button>
            }
          </div>
        </div>

        <div class="stack" style="gap:6px">
          <span class="mut small" id="preset-label">Glass</span>
          <div class="seg glass" role="radiogroup" aria-labelledby="preset-label" style="align-self:start;flex-wrap:wrap">
            @for (p of presets; track p.name) {
              <button type="button" role="radio" [attr.aria-checked]="preset() === p.name" (click)="glass.preset(p.cards, p.buttons)">{{ p.name }}</button>
            }
          </div>
        </div>

        @for (k of kinds; track k.id) {
          <label class="slider">
            <span>{{ k.label }}</span>
            <b class="num">{{ glass[k.id]() }}</b>
            <input type="range" min="0" max="100" step="5" [value]="glass[k.id]()" (input)="glass.set(k.id, +$any($event.target).value)" [disabled]="glass.reduced" />
          </label>
        }
        @if (glass.reduced) {
          <div class="notice small">Your system asks for reduced transparency, so glass stays off.</div>
        }
        <div class="row-wrap">
          <button appButton type="button" (click)="glass.reset()">Reset to default</button>
          <span class="mut small">Saved on this device.</span>
        </div>
      </section>

      <section class="box sec" aria-labelledby="me">
        <h2 id="me">Profile</h2>
        <div><b>{{ auth.me()?.name }}</b><div class="mut small">{{ auth.me()?.email }}</div></div>
        <div class="later">Name, weekly capacity, skills and security (password, 2FA) come in January.</div>
      </section>

      <app-notification-prefs id="notifications" class="box" style="grid-column:1 / -1" role="region" aria-labelledby="notif" />

      <app-your-data aria-labelledby="data" role="region" />
    </div>
  `,
})
export class Profile {
  /** Signed-in user and auth calls. */
  protected readonly auth = inject(AuthService);
  /** Light/dark theme. */
  protected readonly theme = inject(ThemeService);
  /** Glass strength settings. */
  protected readonly glass = inject(GlassService);
  /** Glass presets. */
  protected readonly presets = GLASS_PRESETS;
  /** Theme options. */
  protected readonly themes: { id: Theme; label: string }[] = [
    { id: 'light', label: 'Light' },
    { id: 'dark', label: 'Dark' },
  ];
  /** The two glass sliders. */
  protected readonly kinds: { id: GlassKind; label: string }[] = [
    { id: 'cards', label: 'Cards' },
    { id: 'buttons', label: 'Buttons' },
  ];
  /** Name of the preset matching the current levels; null for custom. */
  protected readonly preset = computed(
    () => GLASS_PRESETS.find((p) => p.cards === this.glass.cards() && p.buttons === this.glass.buttons())?.name ?? null,
  );
}
