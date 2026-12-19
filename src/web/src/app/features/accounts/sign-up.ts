import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { Problem, problem } from '../../core/api/api';
import { AuthService } from '../../core/auth/auth.service';
import { Button, Field } from '../../shared/ui/button';
import { TERMS_VERSION } from '../marketing/legal.config';
import { AuthCard } from './auth-card';

@Component({
  selector: 'app-sign-up',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [AuthCard, ReactiveFormsModule, RouterLink, Button, Field],
  template: `
    <app-auth-card style="--w: 440px">
      <h1>Create your workspace</h1>
      <div class="mut">Free for up to 10 users. No card needed.</div>
      <button appButton type="button" disabled>Continue with Google (January)</button>
      <div class="mut" style="text-align:center">or</div>
      <form class="stack" [formGroup]="form" (ngSubmit)="submit()" novalidate>
        <label class="label">Full name <input appField formControlName="name" autocomplete="name" placeholder="Your name" required /></label>
        <label class="label">Work email <input appField type="email" formControlName="email" autocomplete="email" placeholder="you@company.com" required /></label>
        <label class="label"
          >Password
          <input appField type="password" formControlName="password" autocomplete="new-password" placeholder="At least 12 characters" required />
        </label>
        <label class="label"
          >Organization name <input appField formControlName="orgName" autocomplete="organization" placeholder="Acme Dev" required />
          <span class="small">Becomes your workspace; you are its Owner.</span>
        </label>
        <label class="label"
          >Beta invite code <input appField formControlName="inviteCode" autocomplete="off" />
          <span class="small">The private beta is by invitation. Joining a teammate's workspace? Use the link in their email instead.</span>
        </label>
        <label class="check"
          ><input type="checkbox" formControlName="acceptTerms" />
          <span>I agree to the <a routerLink="/legal/terms" target="_blank">Terms</a> (version {{ termsVersion }}) and the
            <a routerLink="/legal/privacy" target="_blank">Privacy Policy</a></span></label
        >
        @if (error(); as e) {
          <div class="alert" role="alert">
            {{ e.title }}
            @if (e.type === 'email-taken') {
              <a routerLink="/app/sign-in">Sign in</a>
            }
          </div>
        }
        <button appButton="primary" type="submit" [disabled]="busy()">Create account</button>
      </form>
      <div class="mut">Already have an account? <a routerLink="/app/sign-in">Sign in</a></div>
    </app-auth-card>
  `,
})
export class SignUp {
  /** Signed-in user and auth calls. */
  private readonly auth = inject(AuthService);
  /** Router, for navigation. */
  private readonly router = inject(Router);
  /** Sign-up fields: name, email, password, workspace, terms, beta code. */
  protected readonly form = inject(FormBuilder).nonNullable.group({
    name: ['', [Validators.required, Validators.maxLength(100)]],
    email: ['', [Validators.required, Validators.email]],
    password: ['', [Validators.required, Validators.minLength(12)]],
    orgName: ['', [Validators.required, Validators.maxLength(100)]],
    inviteCode: [''],
    acceptTerms: [false, Validators.requiredTrue],
  });
  /** Terms version the user accepts (stored with the account on the server). */
  protected readonly termsVersion = TERMS_VERSION;
  /** True while a request is running (disables buttons). */
  protected readonly busy = signal(false);
  /** Error text to show; null when none. */
  protected readonly error = signal<Problem | null>(null);

  /** Checks the form and creates the account and workspace. */
  protected async submit(): Promise<void> {
    const f = this.form.controls;
    const msg = f.name.invalid
      ? 'Enter your name.'
      : f.email.invalid
        ? 'Enter a valid email address.'
        : f.password.invalid
          ? 'Use at least 12 characters for your password.'
          : f.orgName.invalid
            ? 'Name your organization.'
            : f.acceptTerms.invalid
              ? 'Please accept the Terms and Privacy Policy.'
              : null;
    if (msg) {
      this.error.set({ status: 0, title: msg });
      return;
    }
    this.busy.set(true);
    this.error.set(null);
    try {
      await this.auth.signUp(this.form.getRawValue());
      await this.router.navigate(['/app/verify-email'], { queryParams: { email: f.email.value } });
    } catch (e) {
      this.error.set(problem(e));
    } finally {
      this.busy.set(false);
    }
  }
}
