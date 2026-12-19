import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, DOCUMENT, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { Problem, problem } from '../../core/api/api';
import { AuthService } from '../../core/auth/auth.service';
import { Button, Field } from '../../shared/ui/button';

/** Profile → Your data: "Download my data" (JSON of the user's own data) and "Delete account" (Privacy needs both). */
@Component({
  selector: 'app-your-data',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, RouterLink, Button, Field],
  host: { class: 'box', style: 'padding:16px;display:flex;flex-direction:column;gap:14px' },
  template: `
    <h2 id="data" style="margin:0;font-size:15px">Your data</h2>
    <div class="mut small">
      Download everything we hold about you as a JSON file, or delete your account. See the <a routerLink="/legal/privacy">Privacy Policy</a>.
    </div>
    <div class="row-wrap">
      <button appButton type="button" [disabled]="busy()" (click)="download()">Download my data</button>
      @if (!confirming()) {
        <button appButton="danger" type="button" (click)="confirming.set(true)">Delete account</button>
      }
    </div>
    @if (confirming()) {
      <form class="stack" (ngSubmit)="remove()">
        <div class="notice small">
          Your name, email and password are removed and you are signed out. Tickets, comments and files you added stay with your team, shown as
          “Deleted user”. This cannot be undone. If you are the only Owner of an organization, make another member Owner first.
        </div>
        <label class="label"
          >Your password to confirm <input appField type="password" name="password" [(ngModel)]="password" autocomplete="current-password" required
        /></label>
        <div class="row-wrap">
          <button appButton="danger" type="submit" [disabled]="busy() || !password">Delete my account</button>
          <button appButton type="button" (click)="confirming.set(false)">Cancel</button>
        </div>
      </form>
    }
    @if (error(); as e) {
      <div class="alert" role="alert">{{ e.title }}</div>
    }
  `,
})
export class YourData {
  /** HTTP client. */
  private readonly http = inject(HttpClient);
  /** Signed-in user. */
  private readonly auth = inject(AuthService);
  /** Router (home after deletion). */
  private readonly router = inject(Router);
  /** Document (download link). */
  private readonly doc = inject(DOCUMENT);
  /** Password typed to confirm deletion. */
  protected password = '';
  /** True while the delete form shows. */
  protected readonly confirming = signal(false);
  /** True while a request runs. */
  protected readonly busy = signal(false);
  /** Error to show. */
  protected readonly error = signal<Problem | null>(null);

  /** Downloads GET /api/me/export as a .json file. */
  protected async download(): Promise<void> {
    await this.run(async () => {
      const blob = await firstValueFrom(this.http.get('/api/me/export', { responseType: 'blob' }));
      const a = this.doc.createElement('a');
      a.href = URL.createObjectURL(blob);
      a.download = 'my-data.json';
      a.click();
      URL.revokeObjectURL(a.href);
    });
  }

  /** Deletes the account (server checks the password and the sole-Owner rule), then leaves the app. */
  protected async remove(): Promise<void> {
    await this.run(async () => {
      await firstValueFrom(this.http.post('/api/me/delete', { password: this.password }));
      this.auth.me.set(null);
      await this.router.navigateByUrl('/');
    });
  }

  /**
   * Runs a request with busy and error state.
   * @param work The request.
   */
  private async run(work: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await work();
    } catch (e) {
      this.error.set(problem(e));
    } finally {
      this.busy.set(false);
    }
  }
}
