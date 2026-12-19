import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

export interface WaitlistForm {
  email: string;
  teamSize: string;
  role: string;
  plan: string;
  /** Honeypot: people never see or fill it. */
  website: string;
}

export interface ContactForm {
  name: string;
  email: string;
  message: string;
  /** Honeypot. */
  website: string;
}

/** Public forms: beta waitlist (double opt-in) and contact. */
@Injectable({ providedIn: 'root' })
export class MarketingApi {
  /** HTTP client. */
  private readonly http = inject(HttpClient);

  /**
   * Joins the waitlist; the server emails a confirm link (once per address).
   * @param body The form.
   */
  joinWaitlist(body: WaitlistForm): Promise<unknown> {
    return firstValueFrom(this.http.post('/api/public/waitlist', body));
  }

  /**
   * Confirms the address from the email link.
   * @param token Token from the link.
   */
  confirmWaitlist(token: string): Promise<unknown> {
    return firstValueFrom(this.http.post('/api/public/waitlist/confirm', { token }));
  }

  /**
   * Sends a contact message (saved, and emailed to the owner).
   * @param body The form.
   */
  contact(body: ContactForm): Promise<unknown> {
    return firstValueFrom(this.http.post('/api/public/contact', body));
  }
}
