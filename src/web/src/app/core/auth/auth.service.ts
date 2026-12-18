import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';

export type OrgRole = 'Owner' | 'Admin' | 'Member' | 'Guest';

export interface Me {
  userId: string;
  name: string;
  email: string;
  orgId: string | null;
  orgName: string | null;
  orgRole: OrgRole | null;
  permissions: string[];
}

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  readonly me = signal<Me | null>(null);
  readonly signedIn = computed(() => this.me() !== null);

  /** Org-level permission check. UI only hides; the server decides. */
  can(permission: string): boolean {
    return this.me()?.permissions.includes(permission) ?? false;
  }

  async load(): Promise<Me | null> {
    try {
      this.me.set(await firstValueFrom(this.http.get<Me>('/api/auth/me')));
    } catch {
      this.me.set(null);
    }
    return this.me();
  }

  async signIn(email: string, password: string): Promise<void> {
    await firstValueFrom(this.http.post('/api/auth/signin', { email, password, remember: true }));
    await this.load();
  }

  async signOut(): Promise<void> {
    await firstValueFrom(this.http.post('/api/auth/signout', {}));
    this.me.set(null);
  }

  signUp(body: { name: string; email: string; password: string; orgName: string; acceptTerms: boolean; inviteCode?: string }): Promise<unknown> {
    return firstValueFrom(this.http.post('/api/auth/signup', body));
  }

  async verifyEmail(userId: string, token: string): Promise<void> {
    await firstValueFrom(this.http.post('/api/auth/verify-email', { userId, token }));
    await this.load();
  }

  resendVerification(email: string): Promise<unknown> {
    return firstValueFrom(this.http.post('/api/auth/resend-verification', { email }));
  }

  forgotPassword(email: string): Promise<unknown> {
    return firstValueFrom(this.http.post('/api/auth/forgot-password', { email }));
  }

  resetPassword(email: string, token: string, password: string): Promise<unknown> {
    return firstValueFrom(this.http.post('/api/auth/reset-password', { email, token, password }));
  }
}

/** Signed-in pages. Sends others to sign in and back afterwards. */
export const authGuard: CanActivateFn = (_route, state) => {
  const auth = inject(AuthService);
  return auth.signedIn() || inject(Router).createUrlTree(['/sign-in'], { queryParams: { returnUrl: state.url } });
};

/** Sign-in / sign-up pages: already signed in → go home. */
export const guestGuard: CanActivateFn = () => !inject(AuthService).signedIn() || inject(Router).createUrlTree(['/']);

/** Only lets a returnUrl point inside this app. */
export function safeReturnUrl(url: string | null | undefined): string {
  return url && url.startsWith('/') && !url.startsWith('//') ? url : '/';
}
