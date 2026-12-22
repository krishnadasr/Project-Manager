import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

/** Password, two-factor and sessions of the signed-in user (FR-1.2). */
@Injectable({ providedIn: 'root' })
export class SecurityApi {
  /** HTTP client for API calls. */
  private readonly http = inject(HttpClient);

  /** Is two-factor on, and how many recovery codes are left. */
  twoFactor(): Promise<{ enabled: boolean; codesLeft: number }> {
    return firstValueFrom(this.http.get<{ enabled: boolean; codesLeft: number }>('/api/me/two-factor'));
  }

  /** Starts setup: the key, and the link for the QR code. */
  setup(): Promise<{ key: string; uri: string }> {
    return firstValueFrom(this.http.post<{ key: string; uri: string }>('/api/me/two-factor/setup', {}));
  }

  /**
   * Turns two-factor on; answers the recovery codes (shown once).
   * @param code Code from the app.
   */
  enable(code: string): Promise<{ recoveryCodes: string[] }> {
    return firstValueFrom(this.http.post<{ recoveryCodes: string[] }>('/api/me/two-factor/enable', { code }));
  }

  /**
   * New recovery codes; the old ones stop working.
   * @param password Current password.
   */
  newCodes(password: string): Promise<{ recoveryCodes: string[] }> {
    return firstValueFrom(this.http.post<{ recoveryCodes: string[] }>('/api/me/two-factor/recovery-codes', { password }));
  }

  /**
   * Turns two-factor off.
   * @param password Current password.
   */
  disable(password: string): Promise<unknown> {
    return firstValueFrom(this.http.post('/api/me/two-factor/disable', { password }));
  }

  /**
   * Changes the password; other devices are signed out.
   * @param current Current password.
   * @param password New password.
   */
  changePassword(current: string, password: string): Promise<unknown> {
    return firstValueFrom(this.http.post('/api/me/password', { current, password }));
  }

  /** Signs out every other device. */
  endOthers(): Promise<unknown> {
    return firstValueFrom(this.http.post('/api/me/sessions/end-others', {}));
  }
}
