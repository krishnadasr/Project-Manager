import { Routes } from '@angular/router';
import { FEATURES } from './features';

const legal = ['privacy', 'terms', 'cookies', 'acceptable-use', 'subprocessors', 'dpa'];

/** Public site at the root. Static paths only (one per registry page) so every page is prerendered. */
export const MARKETING_ROUTES: Routes = [
  {
    path: '',
    // Lazy so marketing, consent and GA code stay out of the app's initial bundle.
    loadComponent: () => import('./site').then((m) => m.Site),
    children: [
      { path: '', pathMatch: 'full', loadComponent: () => import('./home').then((m) => m.Home) },
      { path: 'features', loadComponent: () => import('./feature-pages').then((m) => m.FeaturesIndex) },
      ...FEATURES.map((f) => ({
        path: `features/${f.slug}`,
        data: { feature: f.slug },
        loadComponent: () => import('./feature-pages').then((m) => m.FeaturePage),
      })),
      { path: 'pricing', loadComponent: () => import('./pricing-page').then((m) => m.PricingPage) },
      { path: 'about', loadComponent: () => import('./forms').then((m) => m.AboutPage) },
      { path: 'contact', loadComponent: () => import('./forms').then((m) => m.ContactPage) },
      { path: 'join-beta', loadComponent: () => import('./forms').then((m) => m.JoinBeta) },
      ...legal.map((doc) => ({ path: `legal/${doc}`, data: { doc }, loadComponent: () => import('./legal-page').then((m) => m.LegalPage) })),
      { path: '404', data: { seo: '404' }, loadComponent: () => import('./not-found').then((m) => m.NotFound) },
      { path: '**', data: { seo: '404' }, loadComponent: () => import('./not-found').then((m) => m.NotFound) },
    ],
  },
];
