import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, OnInit, inject, input, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { problem } from '../../core/api/api';
import { AuthService } from '../../core/auth/auth.service';
import { Button, Field } from '../../shared/ui/button';
import { AuthCard } from './auth-card';

interface InviteView {
  orgName: string;
  email: string;
  role: string;
  invitedBy: string;
  isPending: boolean;
  accountExists: boolean;
}

@Component({
  selector: 'app-accept-invite',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [AuthCard, ReactiveFormsModule, RouterLink, Button, Field],
  template: `
    <app-auth-card>
      @if (invite(); as i) {
        <h1>Join {{ i.orgName }}</h1>
        @if (!i.isPending) {
          <div class="alert" role="alert">This invite has expired. Ask {{ i.invitedBy }} for a new one.</div>
        } @else {
          <div class="mut">{{ i.invitedBy }} invited you as {{ i.role === 'Admin' ? 'an Org Admin' : 'a ' + i.role }}.</div>
          <form class="stack" [formGroup]="form" (ngSubmit)="submit(i)" novalidate>
            <label class="label">Email <input appField [value]="i.email" disabled /></label>
            @if (!i.accountExists) {
              <label class="label">Full name <input appField formControlName="name" autocomplete="name" required /></label>
            }
            <label class="label"
              >{{ i.accountExists ? 'Your password' : 'Choose a password' }}
              <input
                appField
                type="password"
                formControlName="password"
                [attr.autocomplete]="i.accountExists ? 'current-password' : 'new-password'"
                [placeholder]="i.accountExists ? '' : 'At least 12 characters'"
                required
              />
            </label>
            @if (!i.accountExists) {
              <label class="check"
                ><input type="checkbox" formControlName="acceptTerms" />
                <span>I agree to the <a routerLink="/legal/terms" target="_blank">Terms</a> and the
                  <a routerLink="/legal/privacy" target="_blank">Privacy Policy</a></span></label
              >
            }
            @if (error()) {
              <div class="alert" role="alert">{{ error() }}</div>
            }
            <button appButton="primary" type="submit" [disabled]="busy()">Join workspace</button>
          </form>
        }
      } @else if (error()) {
        <h1>Invite</h1>
        <div class="alert" role="alert">{{ error() }}</div>
        <a routerLink="/app/sign-in">Go to sign in</a>
      } @else {
        <h1>Loading invite…</h1>
      }
    </app-auth-card>
  `,
})
export class AcceptInvite implements OnInit {
  /** Token from the email link (query param). */
  readonly token = input('');
  /** HTTP client for API calls. */
  private readonly http = inject(HttpClient);
  /** Signed-in user and auth calls. */
  private readonly auth = inject(AuthService);
  /** Router, for navigation. */
  private readonly router = inject(Router);
  /** Name (new accounts) and password. */
  protected readonly form = inject(FormBuilder).nonNullable.group({ name: [''], password: ['', Validators.required], acceptTerms: [false] });
  /** The invite being accepted; null while loading. */
  protected readonly invite = signal<InviteView | null>(null);
  /** True while a request is running (disables buttons). */
  protected readonly busy = signal(false);
  /** Error text to show; null when none. */
  protected readonly error = signal<string | null>(null);

  /** Loads the invite behind the link (or shows it expired). */
  async ngOnInit(): Promise<void> {
    try {
      this.invite.set(await firstValueFrom(this.http.get<InviteView>(`/api/invites/${encodeURIComponent(this.token())}`)));
    } catch (e) {
      this.error.set(problem(e).title);
    }
  }

  /**
   * Accepts the invite (creating the account if new) and opens the app.
   * @param i The invite being accepted.
   */
  protected async submit(i: InviteView): Promise<void> {
    const { name, password, acceptTerms } = this.form.getRawValue();
    if (!password || (!i.accountExists && !name.trim())) {
      this.error.set(i.accountExists ? 'Enter your password.' : 'Enter your name and a password.');
      return;
    }
    if (!i.accountExists && !acceptTerms) {
      this.error.set('Please accept the Terms and Privacy Policy.');
      return;
    }
    this.busy.set(true);
    this.error.set(null);
    try {
      await firstValueFrom(this.http.post(`/api/invites/${encodeURIComponent(this.token())}/accept`, { name, password, acceptTerms }));
      await this.auth.load();
      await this.router.navigateByUrl('/app');
    } catch (e) {
      this.error.set(problem(e).title);
    } finally {
      this.busy.set(false);
    }
  }
}
