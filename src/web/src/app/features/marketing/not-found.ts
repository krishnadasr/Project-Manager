import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Button } from '../../shared/ui/button';

/** Marketing 404 (canvas NotFound). Prerendered as /404; the server returns it with status 404 for unknown public paths. */
@Component({
  selector: 'app-not-found',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, Button],
  styles: `
    section { align-self: center; width: min(100%, 680px); margin: clamp(24px, 8vh, 90px) 0; padding: clamp(36px, 7vw, 72px) clamp(20px, 5vw, 56px); display: flex; flex-direction: column; gap: 18px; align-items: center; text-align: center; }
  `,
  template: `
    <section class="lg">
      <h1>Page not found</h1>
      <div class="mk-lead">The page may have moved, or the link may be wrong.</div>
      <div class="mk-ctas" style="justify-content:center">
        <a appButton="primary" routerLink="/">Go to the home page</a>
        <a appButton routerLink="/app/sign-in">Sign in</a>
      </div>
    </section>
  `,
})
export class NotFound {}
