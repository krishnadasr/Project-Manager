import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Button } from '../../shared/ui/button';

/** The navy "Start free today" panel at the end of the selling pages. */
@Component({
  selector: 'app-cta',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, Button],
  template: `
    <section class="mk-cta" aria-labelledby="cta">
      <span class="mk-orb" aria-hidden="true"></span>
      <div>
        <h2 id="cta">Start free today</h2>
        <p>Free for up to 10 users. No card needed. Paid plans are free during the beta.</p>
        <span class="mk-ctas">
          <a appButton="primary" routerLink="/join-beta">Join the beta</a>
          <a appButton routerLink="/pricing">See pricing</a>
        </span>
      </div>
    </section>
  `,
})
export class Cta {}
