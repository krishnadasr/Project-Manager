import { provideHttpClient, withFetch, withInterceptors } from '@angular/common/http';
import { ApplicationConfig, Injectable, inject, isDevMode, provideAppInitializer, provideBrowserGlobalErrorListeners } from '@angular/core';
import { Title } from '@angular/platform-browser';
import { RouterStateSnapshot, TitleStrategy, provideRouter, withComponentInputBinding } from '@angular/router';
import { provideServiceWorker } from '@angular/service-worker';
import { routes } from './app.routes';
import { apiInterceptor } from './core/api/api';
import { AuthService } from './core/auth/auth.service';
import { BRAND } from './core/brand';

@Injectable()
class BrandTitle extends TitleStrategy {
  /** Sets the browser tab title. */
  private readonly title = inject(Title);

  /**
   * Sets the tab title to "Page · Brand".
   * @param state The router state being shown.
   */
  override updateTitle(state: RouterStateSnapshot): void {
    const page = this.buildTitle(state);
    this.title.setTitle(page ? `${page} · ${BRAND.name}` : BRAND.name);
  }
}

/** App-wide providers: HTTP, auth load, router, service worker, titles. */
export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideHttpClient(withFetch(), withInterceptors([apiInterceptor])),
    // Know who is signed in before the first route guard runs.
    provideAppInitializer(() => inject(AuthService).load()),
    provideRouter(routes, withComponentInputBinding()),
    { provide: TitleStrategy, useClass: BrandTitle },
    provideServiceWorker('ngsw-worker.js', {
      enabled: !isDevMode(),
      registrationStrategy: 'registerWhenStable:30000',
    }),
  ],
};
