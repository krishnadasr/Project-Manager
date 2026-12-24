import { ChangeDetectionStrategy, Component, DOCUMENT, Injectable, InjectionToken, PLATFORM_ID, inject, signal } from '@angular/core';
import { isPlatformBrowser } from '@angular/common';
import { RouterLink } from '@angular/router';
import { Button } from '../../shared/ui/button';
import { GA4_ID } from './services';

/** localStorage key of the visitor's choice. */
export const CONSENT_KEY = 'pm.consent';
/** A choice is kept 6 months, then the banner asks again. */
export const CONSENT_MAX_AGE_MS = 182 * 24 * 3600 * 1000;
/** GA4 measurement id (a token so tests can set one). Empty = analytics off. */
export const GA4_MEASUREMENT_ID = new InjectionToken<string>('GA4_MEASUREMENT_ID', { factory: () => GA4_ID });

export type ConsentChoice = 'accepted' | 'rejected';
/** Conversion events sent to GA4 (only once the visitor accepted). */
export type MarketingEvent = 'join_beta_submit' | 'signup_start' | 'pricing_view' | 'contact_submit';

type Gtag = (...args: unknown[]) => void;

/**
 * Cookie consent + GA4. Necessary only by default; GA loads only after "Accept", only on marketing pages.
 * Consent Mode v2 defaults (all denied) are set by the inline script in index.html before any tag can load.
 */
@Injectable({ providedIn: 'root' })
export class Consent {
  /** The document (server or browser). */
  private readonly doc = inject(DOCUMENT);
  /** True in the browser (false while prerendering). */
  private readonly browser = isPlatformBrowser(inject(PLATFORM_ID));
  /** GA4 measurement id. */
  private readonly gaId = inject(GA4_MEASUREMENT_ID);
  /** The saved choice; null = not asked yet (or expired). */
  readonly choice = signal<ConsentChoice | null>(this.read());
  /** True while the banner shows. */
  readonly open = signal(this.browser && this.choice() === null);
  /** True once the GA script tag was added. */
  private loaded = false;

  /** Reads a choice younger than 6 months. */
  private read(): ConsentChoice | null {
    if (!this.browser) return null;
    try {
      const v = JSON.parse(localStorage.getItem(CONSENT_KEY) ?? 'null') as { choice: ConsentChoice; at: number } | null;
      return v && Date.now() - v.at < CONSENT_MAX_AGE_MS ? v.choice : null;
    } catch {
      return null;
    }
  }

  /**
   * Saves the choice and applies it.
   * @param choice Accepted or rejected.
   */
  set(choice: ConsentChoice): void {
    localStorage.setItem(CONSENT_KEY, JSON.stringify({ choice, at: Date.now() }));
    this.choice.set(choice);
    this.open.set(false);
    this.gtag()?.('consent', 'update', { analytics_storage: choice === 'accepted' ? 'granted' : 'denied' });
    this.start();
  }

  /** Loads GA4 when the visitor accepted (call on each marketing page). Does nothing on the server or in /app. */
  start(): void {
    if (!this.browser || this.loaded || !this.gaId || this.choice() !== 'accepted' || this.doc.location.pathname.startsWith('/app')) return;
    this.loaded = true;
    const s = this.doc.createElement('script');
    s.async = true;
    s.src = `https://www.googletagmanager.com/gtag/js?id=${encodeURIComponent(this.gaId)}`;
    this.doc.head.appendChild(s);
    const g = this.gtag();
    g?.('consent', 'update', { analytics_storage: 'granted' });
    g?.('js', new Date());
    g?.('config', this.gaId);
  }

  /**
   * Sends a conversion event (no-op without consent).
   * @param name Event name.
   */
  event(name: MarketingEvent): void {
    if (this.loaded) this.gtag()?.('event', name);
  }

  /** The gtag function defined by the index.html script (absent in tests unless set). */
  private gtag(): Gtag | undefined {
    return (this.doc.defaultView as unknown as { gtag?: Gtag } | null)?.gtag;
  }
}

/** The small consent banner (bottom of every marketing page). */
@Component({
  selector: 'app-consent-banner',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Button, RouterLink],
  styles: `
    :host { position: fixed; left: 16px; right: 16px; bottom: 16px; z-index: 50; display: flex; justify-content: center; pointer-events: none; }
    .lg { pointer-events: auto; max-width: 640px; padding: 16px 18px; --mk-lg-drop: 0.02; display: flex; flex-wrap: wrap; gap: 10px 14px; align-items: center; }
    p { margin: 0; flex: 1 1 260px; }
  `,
  template: `
    @if (consent.open()) {
      <section class="lg" role="region" aria-label="Cookie consent">
        <p>
          We use only necessary storage unless you accept analytics.
          <a routerLink="/legal/cookies">Cookie policy</a>
        </p>
        <button appButton type="button" (click)="consent.set('rejected')">Necessary only</button>
        <button appButton="primary" type="button" (click)="consent.set('accepted')">Accept</button>
      </section>
    }
  `,
})
export class ConsentBanner {
  /** Consent state. */
  protected readonly consent = inject(Consent);
}
