import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { Problem, problem } from '../../core/api/api';
import { AuthService, safeReturnUrl } from '../../core/auth/auth.service';
import { Button, Field } from '../../shared/ui/button';
import { AuthCard } from './auth-card';

@Component({
  selector: 'app-sign-in',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [AuthCard, ReactiveFormsModule, RouterLink, Button, Field],
  template: `
    <app-auth-card>
      @if (needsCode()) {
        <h1>Enter your code</h1>
        <form class="stack" (submit)="$event.preventDefault(); second(code.value, remember.checked)">
          <label class="label">{{ recovery() ? 'Recovery code' : '6-digit code from your authenticator app' }}
            <input appField #code [attr.inputmode]="recovery() ? null : 'numeric'" autocomplete="one-time-code" required /></label>
          <label style="display:flex;gap:8px;align-items:center" [hidden]="recovery()"><input type="checkbox" #remember /> Don’t ask on this device for 30 days</label>
          @if (error(); as e) {
            <div class="alert" role="alert">{{ e.title }}</div>
          }
          <button appButton="primary" type="submit" [disabled]="busy()">Continue</button>
        </form>
        <div class="row-wrap">
          <button appButton="flat" type="button" (click)="recovery.set(!recovery()); error.set(null)">{{ recovery() ? 'Use the app instead' : 'Use a recovery code' }}</button>
          <button appButton="flat" type="button" (click)="needsCode.set(false); error.set(null)">Back</button>
        </div>
        <div class="mut small">Lost your phone and your codes? Ask an admin of your organization to reset two-factor.</div>
      } @else {
      <h1>Sign in</h1>
      <form class="stack" [formGroup]="form" (ngSubmit)="submit()" novalidate>
        <label class="label">Email <input appField type="email" formControlName="email" autocomplete="email" required /></label>
        <label class="label">Password <input appField type="password" formControlName="password" autocomplete="current-password" required /></label>
        <a class="mut small" routerLink="/app/forgot-password">Forgot password?</a>
        @if (error(); as e) {
          <div class="alert" role="alert">
            {{ e.title }}
            @if (e.type === 'email-not-verified') {
              <button appButton="flat" type="button" (click)="resend()">Resend email</button>
            }
          </div>
        }
        @if (sent()) {
          <div class="notice" role="status">Check your email for a new link.</div>
        }
        <button appButton="primary" type="submit" [disabled]="busy()">Sign in</button>
      </form>
      <div class="mut">New here? <a routerLink="/app/sign-up">Create a workspace</a></div>
      <div class="mut small">See our <a routerLink="/legal/terms">Terms</a> and <a routerLink="/legal/privacy">Privacy Policy</a>.</div>
      }
    </app-auth-card>
  `,
})
export class SignIn {
  /** Page to return to after sign-in (query param). */
  readonly returnUrl = input<string>();
  /** Signed-in user and auth calls. */
  private readonly auth = inject(AuthService);
  /** Router, for navigation. */
  private readonly router = inject(Router);
  /** Email and password. */
  protected readonly form = inject(FormBuilder).nonNullable.group({
    email: ['', [Validators.required, Validators.email]],
    password: ['', Validators.required],
  });
  /** True while a request is running (disables buttons). */
  protected readonly busy = signal(false);
  /** Error text to show; null when none. */
  protected readonly error = signal<Problem | null>(null);
  /** True after the password when a two-factor code is still needed. */
  protected readonly needsCode = signal(false);
  /** True when typing a recovery code instead of an app code. */
  protected readonly recovery = signal(false);
  /** True once the email has been sent. */
  protected readonly sent = signal(false);

  /** Signs in, then returns to the page the user came from. */
  protected async submit(): Promise<void> {
    if (this.form.invalid) {
      this.error.set({ status: 0, title: 'Enter your email and password.' });
      return;
    }
    this.busy.set(true);
    this.error.set(null);
    try {
      const { email, password } = this.form.getRawValue();
      if (await this.auth.signIn(email, password)) {
        this.needsCode.set(true);
        return;
      }
      await this.router.navigateByUrl(safeReturnUrl(this.returnUrl()));
    } catch (e) {
      this.error.set(problem(e));
    } finally {
      this.busy.set(false);
    }
  }

  /**
   * Finishes the sign-in with a code.
   * @param code What was typed.
   * @param remember Skip this step on this device for 30 days.
   */
  protected async second(code: string, remember: boolean): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await this.auth.twoFactor(code, this.recovery(), remember && !this.recovery());
      await this.router.navigateByUrl(safeReturnUrl(this.returnUrl()));
    } catch (e) {
      const p = problem(e);
      this.error.set(p);
      if (p.type === 'start-again') this.needsCode.set(false);
    } finally {
      this.busy.set(false);
    }
  }

  /** Sends a new verify-email link to the typed email. */
  protected async resend(): Promise<void> {
    await this.auth.resendVerification(this.form.getRawValue().email);
    this.error.set(null);
    this.sent.set(true);
  }
}
