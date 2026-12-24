import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

/** Google and Microsoft sign-in (FR-13.1). While it is switched off the server offers no providers and has no other address of this. */
@Injectable({ providedIn: 'root' })
export class ExternalApi {
  /** HTTP client for API calls. */
  private readonly http = inject(HttpClient);

  /** Providers that are switched on; empty while off. */
  async providers(): Promise<string[]> {
    return (await firstValueFrom(this.http.get<{ providers: string[] }>('/api/public/sign-in-options'))).providers;
  }

  /** The person the provider just sent back, waiting for the rest of the sign-up. */
  pending(): Promise<{ provider: string; email: string; name: string }> {
    return firstValueFrom(this.http.get<{ provider: string; email: string; name: string }>('/api/auth/external/pending'));
  }

  /**
   * Finishes a sign-up without a password.
   * @param body Name, workspace, terms, beta code.
   */
  signUp(body: { name: string; orgName: string; acceptTerms: boolean; inviteCode: string }): Promise<{ email: string; verify: boolean }> {
    return firstValueFrom(this.http.post<{ email: string; verify: boolean }>('/api/auth/external/signup', body));
  }

  /** Connects the waiting login to the account that just signed in with its password. */
  link(): Promise<unknown> {
    return firstValueFrom(this.http.post('/api/auth/external/link', {}));
  }

  /** Connected providers of the signed-in user. */
  connected(): Promise<string[]> {
    return firstValueFrom(this.http.get<string[]>('/api/me/external-logins'));
  }

  /**
   * Removes a connected provider.
   * @param provider Its name.
   */
  disconnect(provider: string): Promise<unknown> {
    return firstValueFrom(this.http.delete(`/api/me/external-logins/${provider}`));
  }
}
