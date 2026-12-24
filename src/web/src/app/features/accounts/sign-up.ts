import { ChangeDetectionStrategy, Component, effect, inject, input, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { Problem, problem } from '../../core/api/api';
import { AuthService } from '../../core/auth/auth.service';
import { Button, Field } from '../../shared/ui/button';
import { TERMS_VERSION } from '../marketing/legal.config';
import { AuthCard } from './auth-card';
import { ExternalButtons } from './external-buttons';
import { ExternalApi } from './external.api';

@Component({
  selector: 'app-sign-up',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [AuthCard, ReactiveFormsModule, RouterLink, Button, ExternalButtons, Field],
  template: `
    <app-auth-card style="--w: 440px">
      <h1>Create your workspace</h1>
      <div class="mut">Free for up to 10 users. No card needed.</div>
      @if (person(); as p) {
        <div class="notice row-wrap"><span class="grow">Signing up as <b>{{ p.email }}</b> with {{ p.provider }}.</span><a routerLink="/app/sign-up">Use a password instead</a></div>
      } @else {
        <app-external-buttons />
      }
      <form class="stack" [formGroup]="form" (ngSubmit)="submit()" novalidate>
        <label class="label">Full name <input appField formControlName="name" autocomplete="name" placeholder="Your name" required /></label>
        @if (!person()) {
        <label class="label">Work email <input appField type="email" formControlName="email" autocomplete="email" placeholder="you@company.com" required /></label>
        <label class="label"
          >Password
          <input appField type="password" formControlName="password" autocomplete="new-password" placeholder="At least 12 characters" required />
        </label>
        }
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
  /** Set when Google or Microsoft sent the person here to finish (?external=1). */
  readonly external = input<string>();
  private readonly externalApi = inject(ExternalApi);
  /** Who the provider said it is; null = the normal form with a password. */
  protected readonly person = signal<{ provider: string; email: string; name: string } | null>(null);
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

  /** Loads the waiting person whenever the page is opened that way, and forgets them when it is not. */
  constructor() {
    effect(() => {
      if (!this.external()) {
        this.person.set(null);
        return;
      }
      this.externalApi.pending().then(
        (p) => {
          this.person.set(p);
          if (!this.form.controls.name.value) this.form.controls.name.setValue(p.name);
        },
        (e: unknown) => this.error.set(problem(e)),
      );
    });
  }

  /** Creates the account of a Google or Microsoft person: signed in at once when the provider proved the address, else by the emailed link. */
  private async finish(): Promise<void> {
    const { name, orgName, acceptTerms, inviteCode } = this.form.getRawValue();
    const r = await this.externalApi.signUp({ name, orgName, acceptTerms, inviteCode });
    if (r.verify) {
      await this.router.navigate(['/app/verify-email'], { queryParams: { email: r.email } });
      return;
    }
    await this.auth.load();
    await this.router.navigateByUrl('/app/welcome');
  }

  /** Checks the form and creates the account and workspace. */
  protected async submit(): Promise<void> {
    const f = this.form.controls;
    const msg = f.name.invalid
      ? 'Enter your name.'
      : !this.person() && f.email.invalid
        ? 'Enter a valid email address.'
        : !this.person() && f.password.invalid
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
      if (this.person()) return await this.finish();
      await this.auth.signUp(this.form.getRawValue());
      await this.router.navigate(['/app/verify-email'], { queryParams: { email: f.email.value } });
    } catch (e) {
      this.error.set(problem(e));
    } finally {
      this.busy.set(false);
    }
  }
}
