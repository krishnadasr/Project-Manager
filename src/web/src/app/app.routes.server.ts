import { RenderMode, ServerRoute } from '@angular/ssr';

/** The app stays client-rendered (index.csr.html); every marketing page is prerendered to static HTML at build time. */
export const serverRoutes: ServerRoute[] = [
  { path: 'app/**', renderMode: RenderMode.Client },
  { path: '**', renderMode: RenderMode.Prerender },
];
