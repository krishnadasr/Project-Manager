import { provideHttpClient, withFetch, withInterceptors } from '@angular/common/http';
import { isPlatformBrowser } from '@angular/common';
import {
  ApplicationConfig,
  Injectable,
  PLATFORM_ID,
  inject,
  isDevMode,
  provideAppInitializer,
  provideBrowserGlobalErrorListeners,
} from '@angular/core';
import { Title, provideClientHydration, withNoIncrementalHydration } from '@angular/platform-browser';
import { RouterStateSnapshot, TitleStrategy, provideRouter, withComponentInputBinding, withInMemoryScrolling } from '@angular/router';
import { provideServiceWorker } from '@angular/service-worker';
import { routes } from './app.routes';
import { apiInterceptor } from './core/api/api';
import { AuthService } from './core/auth/auth.service';
import { BRAND } from './core/brand';
import { pageFor } from './features/marketing/pages';
import { Seo } from './features/marketing/seo.service';

@Injectable()
class BrandTitle extends TitleStrategy {
  /** Sets the browser tab title. */
  private readonly title = inject(Title);
  /** Head tags for marketing pages (and noindex for the app). */
  private readonly seo = inject(Seo);

  /**
   * Marketing pages: title and head tags from the page registry. App pages: "Page · Brand", noindex.
   * @param state The router state being shown.
   */
  override updateTitle(state: RouterStateSnapshot): void {
    if (!state.url.startsWith('/app')) {
      let leaf = state.root;
      while (leaf.firstChild) leaf = leaf.firstChild;
      const path = (leaf.data['seo'] as string | undefined) ?? state.url.split(/[?#]/)[0].slice(1);
      const page = pageFor(path) ?? pageFor('404');
      if (page) return this.seo.apply(page);
    }
    this.seo.app();
    const page = this.buildTitle(state);
    this.title.setTitle(page ? `${page} · ${BRAND.name}` : BRAND.name);
  }
}

/** True when this page load is inside the app (/app); the service worker serves the app only, not the marketing pages. */
const inApp = () => typeof location !== 'undefined' && location.pathname.startsWith('/app');

/** App-wide providers: HTTP, auth load, router, hydration of prerendered pages, service worker, titles. */
export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideHttpClient(withFetch(), withInterceptors([apiInterceptor])),
    // Know who is signed in before the first route guard runs (browser only: prerendering has no session).
    provideAppInitializer(() => (isPlatformBrowser(inject(PLATFORM_ID)) ? inject(AuthService).load() : undefined)),
    provideRouter(routes, withComponentInputBinding(), withInMemoryScrolling({ anchorScrolling: 'enabled', scrollPositionRestoration: 'enabled' })),
    // No event replay or incremental hydration: both add per-page inline scripts the CSP would have to hash.
    provideClientHydration(withNoIncrementalHydration()),
    { provide: TitleStrategy, useClass: BrandTitle },
    provideServiceWorker('ngsw-worker.js', {
      enabled: !isDevMode() && inApp(),
      registrationStrategy: 'registerWhenStable:30000',
    }),
  ],
};
