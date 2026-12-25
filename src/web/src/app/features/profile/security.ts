import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { problem } from '../../core/api/api';
import { AuthService } from '../../core/auth/auth.service';
import { Badge } from '../../shared/ui/avatar-badge';
import { Button, Field } from '../../shared/ui/button';
import { Toasts } from '../../shared/ui/toast';
import { ExternalApi } from '../accounts/external.api';
import { SecurityApi } from './security.api';
import { RecoveryCodes, TwoFactorSetup } from './two-factor-setup';

/** Profile > Security: password, two-factor, other devices (canvas Profile). */
@Component({
  selector: 'app-security',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Badge, Button, Field, RecoveryCodes, TwoFactorSetup],
  host: { class: 'box', style: 'padding:16px;display:flex;flex-direction:column;gap:14px' },
  styles: `
    h2 { margin: 0; font-size: 15px; }
    .part + .part { border-top: 1px solid var(--line); padding-top: 14px; }
    .part { display: flex; flex-direction: column; gap: 10px; }
  `,
  template: `
    <h2 id="security">Security</h2>
    <div class="part">
      <div class="row-wrap">
        <b class="grow">Two-factor sign-in</b>
        @if (state(); as s) {
          @if (open() !== 'setup') { <app-badge [tone]="s.enabled ? 'ok' : 'watch'">{{ s.enabled ? 'On' : 'Off' }}</app-badge> }
        }
      </div>
      @if (codes(); as c) {
        <app-recovery-codes [codes]="c" (saved)="codes.set(null)" />
      } @else if (open() === 'setup') {
        <app-two-factor-setup (done)="finished()" />
      } @else if (state(); as s) {
        <div class="mut small">
          {{ s.enabled ? 'A code from your phone is asked at sign-in. ' + s.codesLeft + ' recovery ' + (s.codesLeft === 1 ? 'code' : 'codes') + ' left.' : 'Ask for a code from your phone after your password.' }}
        </div>
        <div class="row-wrap">
          @if (!s.enabled) {
            <button appButton="primary" type="button" (click)="show('setup')">Set up two-factor</button>
          } @else {
            <button appButton type="button" (click)="show('codes')">New recovery codes</button>
            <button appButton="danger" type="button" (click)="show('disable')">Turn off</button>
          }
        </div>
      }
      @if (open() === 'codes' || open() === 'disable') {
        <form class="stack" (submit)="$event.preventDefault(); confirm(pw.value)">
          <label class="label">Your password to confirm <input appField #pw type="password" autocomplete="current-password" required /></label>
          <div class="row-wrap">
            <button [appButton]="open() === 'disable' ? 'danger' : 'primary'" type="submit" [disabled]="busy()">{{ open() === 'disable' ? 'Turn off two-factor' : 'Make new codes' }}</button>
            <button appButton type="button" (click)="show(null)">Cancel</button>
          </div>
        </form>
      }
    </div>
    <div class="part">
      <b>Password</b>
      @if (open() === 'password') {
        <form class="stack" (submit)="$event.preventDefault(); change(cur.value, next.value)">
          <label class="label">Current password <input appField #cur type="password" autocomplete="current-password" required /></label>
          <label class="label">New password <input appField #next type="password" autocomplete="new-password" required /></label>
          <div class="mut small">Your other devices are signed out within a minute.</div>
          <div class="row-wrap">
            <button appButton="primary" type="submit" [disabled]="busy()">Change password</button>
            <button appButton type="button" (click)="show(null)">Cancel</button>
          </div>
        </form>
      } @else {
        <div class="row-wrap"><button appButton type="button" (click)="show('password')">Change password</button></div>
      }
    </div>
    @if (connected().length) {
      <div class="part">
        <b>Connected sign-ins</b>
        @for (p of connected(); track p) {
          <div class="row-wrap"><span class="grow">{{ p }}</span><button appButton type="button" [disabled]="busy()" (click)="disconnect(p)">Disconnect<span class="sr-only"> {{ p }}</span></button></div>
        }
      </div>
    }
    <div class="part">
      <b>Devices</b>
      <div class="row-wrap"><button appButton type="button" [disabled]="busy()" (click)="endOthers()">Sign out other devices</button></div>
    </div>
    @if (error()) {
      <div class="alert" role="alert">{{ error() }}</div>
    }
  `,
})
export class Security {
  /** Security API client. */
  private readonly api = inject(SecurityApi);
  /** Signed-in user. */
  private readonly auth = inject(AuthService);
  /** Shows toast messages. */
  private readonly toasts = inject(Toasts);
  /** Two-factor state; null while loading. */
  protected readonly state = signal<{ enabled: boolean; codesLeft: number } | null>(null);
  /** The form that is open. */
  protected readonly open = signal<'setup' | 'codes' | 'disable' | 'password' | null>(null);
  /** Fresh recovery codes to show. */
  protected readonly codes = signal<string[] | null>(null);
  /** True while a request is running (disables buttons). */
  protected readonly busy = signal(false);
  /** Error text to show; null when none. */
  protected readonly error = signal<string | null>(null);
  /** Google or Microsoft sign-in API. */
  private readonly external = inject(ExternalApi);
  /** Connected Google or Microsoft sign-ins. */
  protected readonly connected = signal<string[]>([]);

  /** Reads the two-factor state. */
  constructor() {
    void this.load();
  }

  /**
   * Opens one form and closes the others.
   * @param form The form, or null.
   */
  protected show(form: 'setup' | 'codes' | 'disable' | 'password' | null): void {
    this.error.set(null);
    this.open.set(form);
  }

  /** Setup is done: the reminder banner goes too. */
  protected finished(): void {
    this.toasts.show('Two-factor is on.');
    this.open.set(null);
    void this.load();
    void this.auth.load();
  }

  /**
   * New codes or turning it off, after the password.
   * @param password Current password.
   */
  protected confirm(password: string): Promise<void> {
    return this.run(async () => {
      if (this.open() === 'disable') {
        await this.api.disable(password);
        this.toasts.show('Two-factor is off.');
      } else this.codes.set((await this.api.newCodes(password)).recoveryCodes);
      await this.load();
    });
  }

  /**
   * Changes the password.
   * @param current Current password.
   * @param next New password.
   */
  protected change(current: string, next: string): Promise<void> {
    return this.run(async () => {
      await this.api.changePassword(current, next);
      this.toasts.show('Password changed.');
    });
  }

  /** Ends the other sessions. */
  protected endOthers(): Promise<void> {
    return this.run(async () => {
      await this.api.endOthers();
      this.toasts.show('Your other devices are signed out within a minute.');
    });
  }

  /**
   * Runs a call; closes the form when it worked.
   * @param call The call.
   */
  private async run(call: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await call();
      this.open.set(null);
    } catch (e) {
      this.error.set(problem(e).title);
    } finally {
      this.busy.set(false);
    }
  }

  /**
   * Removes a connected sign-in.
   * @param provider Its name.
   */
  protected disconnect(provider: string): Promise<void> {
    return this.run(async () => {
      await this.external.disconnect(provider);
      this.connected.update((all) => all.filter((p) => p !== provider));
      this.toasts.show(`${provider} is disconnected.`);
    });
  }

  /** Reads the two-factor state, and the connected sign-ins when any provider is switched on. */
  private async load(): Promise<void> {
    this.state.set(await this.api.twoFactor().catch(() => null));
    const providers = await this.external.providers().catch(() => []);
    if (providers.length) this.connected.set(await this.external.connected().catch(() => []));
  }
}
