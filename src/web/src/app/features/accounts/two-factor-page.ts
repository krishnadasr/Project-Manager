import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { AuthService } from '../../core/auth/auth.service';
import { Button } from '../../shared/ui/button';
import { TwoFactorSetup } from '../profile/two-factor-setup';
import { AuthCard } from './auth-card';

/** The only page left when the org requires two-factor and the seven days are over (FR-1.2). */
@Component({
  selector: 'app-two-factor-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [AuthCard, Button, TwoFactorSetup],
  template: `
    <app-auth-card>
      <h1>Set up two-factor</h1>
      <div class="mut">{{ auth.me()?.orgName }} requires a second step at sign-in. Set it up to continue.</div>
      <app-two-factor-setup (done)="leave('/app')" />
      <button appButton="flat" type="button" (click)="signOut()">Sign out</button>
    </app-auth-card>
  `,
})
export class TwoFactorPage {
  /** Signed-in user and auth calls. */
  protected readonly auth = inject(AuthService);

  /**
   * A full page load, so every page starts without the block.
   * @param to Where to go.
   */
  protected leave(to: string): void {
    location.assign(to);
  }

  /** Signs out. */
  protected async signOut(): Promise<void> {
    await this.auth.signOut();
    this.leave('/app/sign-in');
  }
}
