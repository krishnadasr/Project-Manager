import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Button } from '../../shared/ui/button';

/** Marketing 404 (canvas NotFound). Prerendered as /404; the server returns it with status 404 for unknown public paths. */
@Component({
  selector: 'app-not-found',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, Button],
  template: `
    <section style="max-width:520px;margin:0 auto;text-align:center;display:flex;flex-direction:column;gap:12px;align-items:center;padding-top:80px">
      <h1>Page not found</h1>
      <div class="mut">The page may have moved, or the link may be wrong.</div>
      <div class="mk-ctas">
        <a appButton="primary" routerLink="/">Go to the home page</a>
        <a appButton routerLink="/app/sign-in">Sign in</a>
      </div>
    </section>
  `,
})
export class NotFound {}
