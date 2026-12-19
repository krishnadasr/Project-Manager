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
      await this.auth.signIn(email, password);
      await this.router.navigateByUrl(safeReturnUrl(this.returnUrl()));
    } catch (e) {
      this.error.set(problem(e));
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
