import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { problem } from '../../core/api/api';
import { Badge } from '../../shared/ui/avatar-badge';

interface InboxView {
  waitlist: { email: string; teamSize: string; role: string; plan: string; confirmed: boolean; createdAt: string }[];
  contact: { name: string; email: string; message: string; createdAt: string }[];
  emailQueue: { pending: number; failed: number; sentLastHour: number; oldestPendingAt: string | null };
}

/** /app/admin/inbox: beta waitlist and contact messages, for the product operators (server config Admin:Emails) only. */
@Component({
  selector: 'app-inbox',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, RouterLink, Badge],
  styles: `
    section { padding: 16px; display: flex; flex-direction: column; gap: 12px; }
    h2 { margin: 0; font-size: 15px; }
    .msg { white-space: pre-wrap; }
  `,
  template: `
    <div class="page-head"><h1 class="grow">Beta inbox</h1><a routerLink="/app/admin/activation">Activation funnel</a></div>
    @if (data(); as d) {
      <section class="box" aria-labelledby="eq">
        <h2 id="eq">Email queue</h2>
        <div style="display:flex;gap:8px;flex-wrap:wrap;align-items:center">
          <app-badge [tone]="d.emailQueue.pending ? 'watch' : 'ok'">{{ d.emailQueue.pending }} waiting</app-badge>
          <app-badge [tone]="d.emailQueue.failed ? 'block' : undefined">{{ d.emailQueue.failed }} failed</app-badge>
          <span class="mut">{{ d.emailQueue.sentLastHour }} sent in the last hour@if (d.emailQueue.oldestPendingAt; as o) { · oldest waiting since {{ o | date: 'HH:mm' }}}</span>
        </div>
      </section>
      <section class="box" aria-labelledby="wl">
        <h2 id="wl">Waitlist ({{ d.waitlist.length }})</h2>
        <table class="table">
          <thead><tr><th scope="col">Email</th><th scope="col">Team</th><th scope="col">Role</th><th scope="col">Plan</th><th scope="col">Status</th><th scope="col">Joined</th></tr></thead>
          <tbody>
            @for (w of d.waitlist; track w.email) {
              <tr>
                <td data-label="Email">{{ w.email }}</td>
                <td data-label="Team">{{ w.teamSize }}</td>
                <td data-label="Role">{{ w.role }}</td>
                <td data-label="Plan">{{ w.plan || '–' }}</td>
                <td data-label="Status"><app-badge [tone]="w.confirmed ? 'ok' : undefined">{{ w.confirmed ? 'Confirmed' : 'Not confirmed' }}</app-badge></td>
                <td data-label="Joined">{{ w.createdAt | date: 'd MMM y' }}</td>
              </tr>
            } @empty {
              <tr><td colspan="6" class="mut">No sign-ups yet.</td></tr>
            }
          </tbody>
        </table>
      </section>
      <section class="box" aria-labelledby="cm">
        <h2 id="cm">Contact messages ({{ d.contact.length }})</h2>
        @for (c of d.contact; track $index) {
          <article class="stack" style="gap:4px">
            <div><b>{{ c.name }}</b>&ngsp;<span class="mut">&lt;{{ c.email }}&gt; · {{ c.createdAt | date: 'd MMM y, HH:mm' }}</span></div>
            <div class="msg">{{ c.message }}</div>
          </article>
        } @empty {
          <div class="mut">No messages yet.</div>
        }
      </section>
    } @else if (error()) {
      <div class="notice">{{ error() }}</div>
    }
  `,
})
export class Inbox implements OnInit {
  /** HTTP client. */
  private readonly http = inject(HttpClient);
  /** Inbox data. */
  protected readonly data = signal<InboxView | null>(null);
  /** Error to show (non-operators get "not found"). */
  protected readonly error = signal<string | null>(null);

  /** Loads the inbox. */
  async ngOnInit(): Promise<void> {
    try {
      this.data.set(await firstValueFrom(this.http.get<InboxView>('/api/admin/inbox')));
    } catch (e) {
      this.error.set(problem(e).status === 404 ? 'This page is only for the product operators.' : problem(e).title);
    }
  }
}
