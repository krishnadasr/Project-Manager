import { ChangeDetectionStrategy, Component, OnInit, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { problem } from '../../core/api/api';
import { NotificationsService } from '../../core/notifications/notifications.service';
import { AuthCard } from '../accounts/auth-card';

/** Target of the "Stop these emails" link (FR-10.3): works without sign-in, turns off one email setting. */
@Component({
  selector: 'app-unsubscribe',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [AuthCard, RouterLink],
  template: `
    <app-auth-card>
      @if (done(); as d) {
        <h1>You’re unsubscribed</h1>
        <div class="notice" role="status">{{ d }} are off.</div>
      } @else if (error(); as e) {
        <h1>Link not valid</h1>
        <div class="alert" role="alert">{{ e }}</div>
      } @else {
        <h1>Unsubscribing…</h1>
      }
      <div class="mut small">Change any notification setting in <a routerLink="/app/profile" fragment="notifications">Profile → Notifications</a>.</div>
    </app-auth-card>
  `,
})
export class Unsubscribe implements OnInit {
  /** Token from the email link (query param). */
  readonly token = input<string>();
  /** Notification API. */
  private readonly svc = inject(NotificationsService);
  /** The setting turned off; null until done. */
  protected readonly done = signal<string | null>(null);
  /** Error text; null when none. */
  protected readonly error = signal<string | null>(null);

  /** Sends the token once. */
  async ngOnInit(): Promise<void> {
    const token = this.token();
    if (!token) {
      this.error.set('This link is missing its code.');
      return;
    }
    try {
      this.done.set((await this.svc.unsubscribe(token)).setting);
    } catch (e) {
      this.error.set(problem(e).status === 400 ? 'This link has expired or is not valid.' : problem(e).title);
    }
  }
}
