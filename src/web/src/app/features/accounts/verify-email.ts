import { ChangeDetectionStrategy, Component, OnInit, inject, input, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { problem } from '../../core/api/api';
import { AuthService } from '../../core/auth/auth.service';
import { Button } from '../../shared/ui/button';
import { AuthCard } from './auth-card';

/** Two states: "check your email" (after sign-up, ?email=) and the link target (?userId=&token=). */
@Component({
  selector: 'app-verify-email',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [AuthCard, RouterLink, Button],
  template: `
    <app-auth-card>
      @if (token()) {
        <h1>{{ error() ? 'Link not valid' : 'Verifying…' }}</h1>
        @if (error(); as e) {
          <div class="alert" role="alert">{{ e }}</div>
          <a routerLink="/app/sign-in">Back to sign in</a>
        }
      } @else {
        <h1>Check your email</h1>
        <div class="mut">
          We sent a link to <b>{{ email() || 'your email' }}</b>. Click it to finish creating your workspace. The link works for 24 hours.
        </div>
        @if (sent()) {
          <div class="notice" role="status">Sent again.</div>
        }
        <div class="row-wrap">
          <button appButton type="button" (click)="resend()" [disabled]="!email()">Resend email</button>
          <a appButton routerLink="/app/sign-up">Change email</a>
        </div>
      }
    </app-auth-card>
  `,
})
export class VerifyEmail implements OnInit {
  /** Email from the link (query param). */
  readonly email = input<string>();
  /** User id from the verify link (query param). */
  readonly userId = input<string>();
  /** Token from the email link (query param). */
  readonly token = input<string>();
  /** Signed-in user and auth calls. */
  private readonly auth = inject(AuthService);
  /** Router, for navigation. */
  private readonly router = inject(Router);
  /** Error text to show; null when none. */
  protected readonly error = signal<string | null>(null);
  /** True once the email has been sent. */
  protected readonly sent = signal(false);

  /** Verifies the email from the link and opens the app. */
  async ngOnInit(): Promise<void> {
    const userId = this.userId();
    const token = this.token();
    if (!userId || !token) {
      return;
    }
    try {
      await this.auth.verifyEmail(userId, token);
      await this.router.navigateByUrl(this.auth.me()?.setupOpen ? '/app/welcome' : '/app');
    } catch (e) {
      this.error.set(problem(e).title);
    }
  }

  /** Sends a new verify-email link. */
  protected async resend(): Promise<void> {
    await this.auth.resendVerification(this.email() ?? '');
    this.sent.set(true);
  }
}
