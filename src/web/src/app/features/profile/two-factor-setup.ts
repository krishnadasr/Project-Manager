import { ChangeDetectionStrategy, Component, DOCUMENT, computed, inject, input, output, signal } from '@angular/core';
import { problem } from '../../core/api/api';
import { BRAND } from '../../core/brand';
import { Button, Field } from '../../shared/ui/button';
import { Toasts } from '../../shared/ui/toast';
import { qrCode } from '../../shared/qr';
import { SecurityApi } from './security.api';

/** The recovery codes, shown once, with copy and download. */
@Component({
  selector: 'app-recovery-codes',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Button],
  styles: `
    ul { display: grid; grid-template-columns: repeat(2, max-content); gap: 6px 24px; margin: 0; padding: 12px 14px; list-style: none; border: 1px solid var(--line); border-radius: 12px; background: var(--sub); font-family: ui-monospace, monospace; }
  `,
  template: `
    <div class="stack" style="gap:12px">
      <b>Save your recovery codes</b>
      <div class="mut small">Each code signs you in once if you lose your phone. They are shown only now.</div>
      <ul aria-label="Recovery codes">
        @for (c of codes(); track c) {
          <li>{{ c }}</li>
        }
      </ul>
      <div class="row-wrap">
        <button appButton type="button" (click)="copy()">Copy</button>
        <button appButton type="button" (click)="download()">Download</button>
        <button appButton="primary" type="button" (click)="saved.emit()">I saved them</button>
      </div>
    </div>
  `,
})
export class RecoveryCodes {
  /** The codes. */
  readonly codes = input.required<string[]>();
  /** The user says they are saved. */
  readonly saved = output<void>();
  /** Document (clipboard, download link). */
  private readonly doc = inject(DOCUMENT);
  /** Shows toast messages. */
  private readonly toasts = inject(Toasts);

  /** Copies them, one per line. */
  protected async copy(): Promise<void> {
    try {
      await this.doc.defaultView!.navigator.clipboard.writeText(this.codes().join('\n'));
      this.toasts.show('Codes copied.');
    } catch {
      this.toasts.show('Couldn’t copy. Use Download instead.');
    }
  }

  /** Saves them as a text file. */
  protected download(): void {
    const a = this.doc.createElement('a');
    a.href = URL.createObjectURL(new Blob([`${BRAND.name} recovery codes\n\n${this.codes().join('\n')}\n`], { type: 'text/plain' }));
    a.download = 'recovery-codes.txt';
    a.click();
    URL.revokeObjectURL(a.href);
  }
}

/** Two-factor setup: scan or type the key, confirm a code, save the recovery codes (canvas Profile > Security, FR-1.2). */
@Component({
  selector: 'app-two-factor-setup',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Button, Field, RecoveryCodes],
  styles: `
    ol { margin: 0; padding-left: 20px; display: grid; gap: 14px; }
    /* A QR code needs dark on light in both themes: the light theme's ink on white. */
    .qr { display: block; width: 190px; height: 190px; margin-top: 8px; border-radius: 12px; border: 1px solid var(--line); background: var(--qr-paper); fill: var(--qr-ink); }
    code { display: inline-block; margin-top: 6px; padding: 6px 10px; border-radius: 10px; background: var(--sub); border: 1px solid var(--line); overflow-wrap: anywhere; user-select: all; }
    input { max-width: 180px; letter-spacing: 0.2em; }
  `,
  template: `
    @if (codes(); as c) {
      <app-recovery-codes [codes]="c" (saved)="done.emit()" />
    } @else if (setup(); as s) {
      <form class="stack" style="gap:14px" (submit)="$event.preventDefault(); confirm(code.value)">
        <ol>
          <li>
            Open your authenticator app and scan this code.
            @if (path(); as p) {
              <svg class="qr" role="img" aria-label="QR code for your authenticator app" [attr.viewBox]="'0 0 ' + p.size + ' ' + p.size" shape-rendering="crispEdges"><path [attr.d]="p.d" /></svg>
            }
          </li>
          <li>Can’t scan it? Type this key instead.<br /><code>{{ s.key }}</code></li>
          <li>
            <label class="label">Enter the 6-digit code from the app <input appField #code inputmode="numeric" autocomplete="one-time-code" maxlength="7" required /></label>
          </li>
        </ol>
        @if (error()) {
          <div class="alert" role="alert">{{ error() }}</div>
        }
        <div class="row-wrap">
          <button appButton="primary" type="submit" [disabled]="busy()">Turn on two-factor</button>
        </div>
      </form>
    } @else if (error()) {
      <div class="alert" role="alert">{{ error() }}</div>
    } @else {
      <div class="mut">Loading…</div>
    }
  `,
})
export class TwoFactorSetup {
  /** Two-factor is on and the codes are saved. */
  readonly done = output<void>();
  /** Security API client. */
  private readonly api = inject(SecurityApi);
  /** Key and link; null while loading. */
  protected readonly setup = signal<{ key: string; uri: string } | null>(null);
  /** Recovery codes once it is on. */
  protected readonly codes = signal<string[] | null>(null);
  /** True while a request is running (disables buttons). */
  protected readonly busy = signal(false);
  /** Error text to show; null when none. */
  protected readonly error = signal<string | null>(null);
  /** The QR code as one SVG path with a 4-module quiet zone. */
  protected readonly path = computed(() => {
    const m = qrCode(this.setup()?.uri ?? '');
    return m && { size: m.length + 8, d: m.flatMap((r, y) => r.map((on, x) => (on ? `M${x + 4} ${y + 4}h1v1h-1z` : ''))).join('') };
  });

  /** Asks for a key at once. */
  constructor() {
    this.api.setup().then((s) => this.setup.set(s), (e) => this.error.set(problem(e).title));
  }

  /**
   * Turns it on with the first code.
   * @param code What was typed.
   */
  protected async confirm(code: string): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      this.codes.set((await this.api.enable(code)).recoveryCodes);
    } catch (e) {
      this.error.set(problem(e).title);
    } finally {
      this.busy.set(false);
    }
  }
}
