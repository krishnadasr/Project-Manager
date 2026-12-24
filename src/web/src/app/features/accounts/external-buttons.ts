import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { Button } from '../../shared/ui/button';
import { ExternalApi } from './external.api';

/** "Continue with Google / Microsoft" above a sign-in or sign-up form (canvas SignIn). Shows nothing while no provider is switched on. */
@Component({
  selector: 'app-external-buttons',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Button],
  template: `
    @if (providers().length) {
      <div class="stack">
        <!-- Real links: the browser leaves the app for the provider's page. -->
        @for (p of providers(); track p) { <a appButton style="justify-content:center" [href]="'/api/auth/external/' + p.toLowerCase() + '/start?returnUrl=' + encode(returnUrl() ?? '/app')">Continue with {{ p }}</a> }
        <div class="mut" style="text-align:center">or</div>
      </div>
    }
  `,
})
export class ExternalButtons {
  /** Page to open afterwards. */
  readonly returnUrl = input<string>();
  protected readonly providers = signal<string[]>([]);
  protected readonly encode = encodeURIComponent;

  /** Asks which providers are on. */
  constructor() {
    inject(ExternalApi).providers().then((p) => this.providers.set(p), () => undefined);
  }
}
