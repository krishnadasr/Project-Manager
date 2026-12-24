import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { OrgTheme } from '../theme/org-theme';
import { OrgThemeService } from '../theme/org-theme.service';

export type OrgRole = 'Owner' | 'Admin' | 'Member' | 'Guest';
/** Org role → display label. */
export const ROLE_LABEL: Record<OrgRole, string> = { Owner: 'Owner', Admin: 'Org Admin', Member: 'Member', Guest: 'Guest' };

export interface Me {
  userId: string;
  name: string;
  email: string;
  orgId: string | null;
  orgName: string | null;
  orgRole: OrgRole | null;
  permissions: string[];
  /** From when two-factor must be on to use the app; null = already on, or optional. */
  twoFactorDeadline?: string | null;
  /** True when the org has a logo. */
  orgLogo?: boolean;
  /** The org's look; null = built in. */
  theme?: OrgTheme | null;
  /** True for org admins while "Getting started" is open. */
  setupOpen?: boolean;
}

@Injectable({ providedIn: 'root' })
export class AuthService {
  /** HTTP client for API calls. */
  private readonly http = inject(HttpClient);
  /** Applies the org's theme once the user is known. */
  private readonly look = inject(OrgThemeService);
  /** The signed-in user; null when signed out. */
  readonly me = signal<Me | null>(null);
  /** True when a user is signed in. */
  readonly signedIn = computed(() => this.me() !== null);

  /**
   * Org-level permission check. UI only hides; the server decides.
   * @param permission An org permission name.
   */
  can(permission: string): boolean {
    return this.me()?.permissions.includes(permission) ?? false;
  }

  /** Loads the signed-in user (null when signed out). */
  async load(): Promise<Me | null> {
    try {
      this.me.set(await firstValueFrom(this.http.get<Me>('/api/auth/me')));
    } catch {
      this.me.set(null);
    }
    if (this.me()) this.look.apply(this.me()!.theme);
    return this.me();
  }

  /**
   * Signs in and loads the user. Answers true when a two-factor code is still needed.
   * @param email The email address.
   * @param password The password.
   */
  async signIn(email: string, password: string): Promise<boolean> {
    const r = await firstValueFrom(this.http.post<{ twoFactor?: boolean } | null>('/api/auth/signin', { email, password, remember: true }));
    if (r?.twoFactor) return true;
    await this.load();
    return false;
  }

  /**
   * Second sign-in step.
   * @param code Code from the app, or a recovery code.
   * @param recovery True for a recovery code.
   * @param rememberDevice Skip this step on this device for 30 days.
   */
  async twoFactor(code: string, recovery: boolean, rememberDevice: boolean): Promise<void> {
    await firstValueFrom(this.http.post('/api/auth/two-factor', { code, recovery, rememberDevice }));
    await this.load();
  }

  /** Signs out and clears the user. */
  async signOut(): Promise<void> {
    await firstValueFrom(this.http.post('/api/auth/signout', {}));
    this.me.set(null);
  }

  /**
   * Creates an account and its workspace.
   * @param body Name, email, password, workspace name, terms, beta code.
   */
  signUp(body: { name: string; email: string; password: string; orgName: string; acceptTerms: boolean; inviteCode?: string }): Promise<unknown> {
    return firstValueFrom(this.http.post('/api/auth/signup', body));
  }

  /**
   * Confirms the email from the link, then loads the user.
   * @param userId User id from the link.
   * @param token Token from the email link.
   */
  async verifyEmail(userId: string, token: string): Promise<void> {
    await firstValueFrom(this.http.post('/api/auth/verify-email', { userId, token }));
    await this.load();
  }

  /**
   * Sends a new verify-email link.
   * @param email The email address.
   */
  resendVerification(email: string): Promise<unknown> {
    return firstValueFrom(this.http.post('/api/auth/resend-verification', { email }));
  }

  /**
   * Emails a password reset link.
   * @param email The email address.
   */
  forgotPassword(email: string): Promise<unknown> {
    return firstValueFrom(this.http.post('/api/auth/forgot-password', { email }));
  }

  /**
   * Sets a new password from a reset link.
   * @param email The email address.
   * @param token Token from the email link.
   * @param password The new password.
   */
  resetPassword(email: string, token: string, password: string): Promise<unknown> {
    return firstValueFrom(this.http.post('/api/auth/reset-password', { email, token, password }));
  }
}

/**
 * Signed-in pages. Sends others to sign in and back afterwards, and people whose two-factor is overdue to its setup.
 * @param _route Unused.
 * @param state The router state (its URL becomes the return URL).
 */
export const authGuard: CanActivateFn = (_route, state) => {
  const me = inject(AuthService).me();
  const router = inject(Router);
  if (!me) return router.createUrlTree(['/app/sign-in'], { queryParams: { returnUrl: state.url } });
  const overdue = !!me.twoFactorDeadline && Date.parse(me.twoFactorDeadline) <= Date.now();
  return !overdue || state.url === '/app/two-factor' || router.createUrlTree(['/app/two-factor']);
};

/** Sign-in / sign-up pages: already signed in → go home. */
export const guestGuard: CanActivateFn = () => !inject(AuthService).signedIn() || inject(Router).createUrlTree(['/app']);

/**
 * Only lets a returnUrl point inside this app.
 * @param url The returnUrl query value.
 */
export function safeReturnUrl(url: string | null | undefined): string {
  return url && url.startsWith('/') && !url.startsWith('//') ? url : '/app';
}
