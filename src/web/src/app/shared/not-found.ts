import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Button } from './ui/button';

/** Unknown address inside the app. */
@Component({
  selector: 'app-not-found',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Button, RouterLink],
  template: `
    <div class="page-head"><h1>Page not found</h1></div>
    <section class="box stack" style="padding:20px">
      <b>There is no page at this address.</b>
      <div class="mut">The link may be old or mistyped.</div>
      <a appButton="primary" routerLink="/app/my-day" style="align-self:start">Go to My Day</a>
    </section>
  `,
})
export class NotFound {}
