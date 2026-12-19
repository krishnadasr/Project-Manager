import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink, RouterOutlet } from '@angular/router';
import { BRAND } from '../../core/brand';
import { ThemeService } from '../../core/theme/theme.service';
import { Button } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { Consent, ConsentBanner } from './consent';

/** Marketing layout (canvas "Design · Marketing"): header, page, footer, consent banner. */
@Component({
  selector: 'app-site',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterOutlet, RouterLink, Button, Icon, ConsentBanner],
  template: `
    <div class="blob" aria-hidden="true" style="width:620px;height:620px;background:var(--blob1);left:-160px;top:-220px;opacity:calc(.75*var(--bop))"></div>
    <div class="blob" aria-hidden="true" style="width:560px;height:560px;background:var(--blob2);right:-140px;top:380px;opacity:calc(.55*var(--bop))"></div>
    <a class="skip sr-only" href="#main">Skip to content</a>
    <header class="mk-head">
      <a routerLink="/" class="mk-logo"><span class="logo" aria-hidden="true"></span><b>{{ brand.name }}</b></a>
      <nav aria-label="Site" class="mk-nav">
        <a routerLink="/features">Features</a>
        <a routerLink="/pricing">Pricing</a>
      </nav>
      <div class="mk-actions">
        <button
          appButton="icon"
          type="button"
          [attr.aria-label]="theme.theme() === 'dark' ? 'Switch to light theme' : 'Switch to dark theme'"
          (click)="theme.toggle()"
        >
          <app-icon [name]="theme.theme() === 'dark' ? 'sun' : 'moon'" />
        </button>
        <a appButton routerLink="/app/sign-in">Sign in</a>
        <a appButton="primary" routerLink="/join-beta">Join the beta</a>
      </div>
    </header>
    <main id="main" class="mk-main"><router-outlet /></main>
    <footer class="mk-foot">
      <div>
        <b>{{ brand.name }}</b>
        <div class="mut">Project management for software teams</div>
      </div>
      <nav aria-label="Product" class="mk-col">
        <b>Product</b>
        <a routerLink="/features">Features</a>
        <a routerLink="/pricing">Pricing</a>
        <a routerLink="/join-beta">Join the beta</a>
      </nav>
      <nav aria-label="Company" class="mk-col">
        <b>Company</b>
        <a routerLink="/about">About</a>
        <a routerLink="/contact">Contact</a>
      </nav>
      <nav aria-label="Legal" class="mk-col">
        <b>Legal</b>
        <a routerLink="/legal/terms">Terms</a>
        <a routerLink="/legal/privacy">Privacy</a>
        <a routerLink="/legal/cookies">Cookies</a>
        <a routerLink="/legal/acceptable-use">Acceptable use</a>
        <a routerLink="/legal/subprocessors">Subprocessors</a>
        <a routerLink="/legal/dpa">DPA</a>
        <button type="button" class="linkish" (click)="consent.open.set(true)">Cookie settings</button>
      </nav>
      <div class="mut small mk-copy">© {{ year }} {{ brand.name }}</div>
    </footer>
    <app-consent-banner />
  `,
})
export class Site {
  /** Product name. */
  protected readonly brand = BRAND;
  /** Light/dark theme. */
  protected readonly theme = inject(ThemeService);
  /** Cookie consent (footer "Cookie settings" reopens it). */
  protected readonly consent = inject(Consent);
  /** Copyright year (fixed at build time on prerendered pages). */
  protected readonly year = new Date().getFullYear();

  constructor() {
    this.consent.start();
  }
}
