import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { problem } from '../../core/api/api';
import { AuthService } from '../../core/auth/auth.service';
import { Button, Field } from '../../shared/ui/button';
import { AuthCard } from './auth-card';

@Component({
  selector: 'app-forgot-password',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [AuthCard, ReactiveFormsModule, RouterLink, Button, Field],
  template: `
    <app-auth-card>
      <h1>Reset your password</h1>
      @if (sent()) {
        <div class="notice" role="status">Check your email. If an account exists, the link is on its way.</div>
      } @else {
        <div class="mut">We will email you a link that works for 30 minutes.</div>
        <form class="stack" [formGroup]="form" (ngSubmit)="submit()" novalidate>
          <label class="label">Email <input appField type="email" formControlName="email" autocomplete="email" required /></label>
          @if (error()) {
            <div class="alert" role="alert">{{ error() }}</div>
          }
          <button appButton="primary" type="submit" [disabled]="busy()">Send reset link</button>
        </form>
      }
      <a routerLink="/app/sign-in">Back to sign in</a>
    </app-auth-card>
  `,
})
export class ForgotPassword {
  /** Signed-in user and auth calls. */
  private readonly auth = inject(AuthService);
  /** Forgot-password form: the email. */
  protected readonly form = inject(FormBuilder).nonNullable.group({ email: ['', [Validators.required, Validators.email]] });
  /** True while a request is running (disables buttons). */
  protected readonly busy = signal(false);
  /** True once the email has been sent. */
  protected readonly sent = signal(false);
  /** Error text to show; null when none. */
  protected readonly error = signal<string | null>(null);

  /** Requests a reset link for the email. */
  protected async submit(): Promise<void> {
    if (this.form.invalid) {
      this.error.set('Enter a valid email address.');
      return;
    }
    this.busy.set(true);
    try {
      await this.auth.forgotPassword(this.form.getRawValue().email);
      this.sent.set(true);
    } catch (e) {
      this.error.set(problem(e).title);
    } finally {
      this.busy.set(false);
    }
  }
}

@Component({
  selector: 'app-reset-password',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [AuthCard, ReactiveFormsModule, RouterLink, Button, Field],
  template: `
    <app-auth-card>
      <h1>Choose a new password</h1>
      @if (done()) {
        <div class="notice" role="status">Password changed. You can sign in now.</div>
        <a appButton="primary" routerLink="/app/sign-in">Sign in</a>
      } @else {
        <form class="stack" [formGroup]="form" (ngSubmit)="submit()" novalidate>
          <label class="label"
            >New password <input appField type="password" formControlName="password" autocomplete="new-password" placeholder="At least 12 characters" required
          /></label>
          <label class="label">Confirm password <input appField type="password" formControlName="confirm" autocomplete="new-password" required /></label>
          @if (error()) {
            <div class="alert" role="alert">{{ error() }}</div>
          }
          <button appButton="primary" type="submit" [disabled]="busy()">Save password</button>
        </form>
      }
    </app-auth-card>
  `,
})
export class ResetPassword {
  /** Email from the link (query param). */
  readonly email = input('');
  /** Token from the email link (query param). */
  readonly token = input('');
  /** Signed-in user and auth calls. */
  private readonly auth = inject(AuthService);
  /** Reset form: new password and its confirmation. */
  protected readonly form = inject(FormBuilder).nonNullable.group({
    password: ['', [Validators.required, Validators.minLength(12)]],
    confirm: [''],
  });
  /** True while a request is running (disables buttons). */
  protected readonly busy = signal(false);
  /** True once the password has been changed. */
  protected readonly done = signal(false);
  /** Error text to show; null when none. */
  protected readonly error = signal<string | null>(null);

  /** Checks both passwords match and sets the new password. */
  protected async submit(): Promise<void> {
    const { password, confirm } = this.form.getRawValue();
    if (this.form.invalid) {
      this.error.set('Use at least 12 characters.');
      return;
    }
    if (password !== confirm) {
      this.error.set('The two passwords don’t match.');
      return;
    }
    this.busy.set(true);
    try {
      await this.auth.resetPassword(this.email(), this.token(), password);
      this.done.set(true);
    } catch (e) {
      this.error.set(problem(e).title);
    } finally {
      this.busy.set(false);
    }
  }
}
