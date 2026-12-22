import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { problem } from '../../core/api/api';
import { AuthService } from '../../core/auth/auth.service';
import { AskData, AskDialog } from '../../shared/ui/ask-dialog';
import { Button, Field } from '../../shared/ui/button';
import { Overlays } from '../../shared/ui/overlays';
import { Toasts } from '../../shared/ui/toast';
import { CalendarFields } from '../projects/calendar-fields';
import { Weekday } from '../projects/projects.api';
import { AdminApi, OrgSettingsView } from './admin.api';

/** Weekday names by their number in the API (0 = Sunday). */
const DAYS: Weekday[] = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];

/** Admin console > Organization: name, logo, calendar, two-factor rule (canvas OrgSettings, FR-2.3, FR-1.2). */
@Component({
  selector: 'app-org-settings',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, Button, CalendarFields, Field],
  styles: `
    section { padding: 16px; margin-bottom: 16px; display: grid; gap: 14px; }
    h2 { margin: 0; font-size: 15px; }
    .two { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 12px; }
    .logo { width: 56px; height: 56px; border-radius: 14px; border: 1px solid var(--line); object-fit: contain; }
    @media (max-width: 600px) { .two { grid-template-columns: minmax(0, 1fr); } }
  `,
  template: `
    <div class="page-head"><h1>Organization</h1></div>
    @if (error()) {
      <div class="alert" role="alert" style="margin-bottom:12px">{{ error() }}</div>
    }
    @if (form(); as f) {
      <section class="box" aria-labelledby="general">
        <h2 id="general">General</h2>
        <div class="two">
          <label class="label">Name <input appField maxlength="100" [value]="f.name" (input)="patch({ name: $any($event.target).value })" /></label>
          <label class="label"
            >Default time zone
            <select appField (change)="patch({ timeZone: $any($event.target).value })">
              @for (z of zones; track z) {
                <option [value]="z" [selected]="z === f.timeZone">{{ z }}</option>
              }
            </select>
          </label>
        </div>
        <div class="row-wrap">
          @if (f.hasLogo) {
            <img class="logo" alt="Current logo" [src]="'/api/org/logo?v=' + version()" />
          }
          <input #file type="file" accept="image/png,image/jpeg,image/webp" hidden (change)="logo(file.files?.[0] ?? null); file.value = ''" />
          <button appButton type="button" [disabled]="busy()" (click)="file.click()">{{ f.hasLogo ? 'Change logo' : 'Upload logo' }}</button>
          @if (f.hasLogo) {
            <button appButton="flat" type="button" [disabled]="busy()" (click)="logo(null)">Remove</button>
          }
          <span class="mut small">PNG, JPEG or WebP, up to 256 KB.</span>
        </div>
      </section>
      <section class="box" aria-labelledby="calendar">
        <h2 id="calendar">Calendar</h2>
        <app-calendar-fields [workingDays]="days(f)" (workingDaysChange)="setDays($event)" [holidays]="f.holidays" (holidaysChange)="patch({ holidays: $event })" />
        <div class="mut small">New projects start with this calendar and follow its changes. A project can set its own under Settings, Sprints.</div>
      </section>
      <div class="row-wrap" style="justify-content:flex-end;margin-bottom:16px"><button appButton="primary" type="button" [disabled]="busy()" (click)="save(f)">Save changes</button></div>
      <section class="box" aria-labelledby="sec">
        <h2 id="sec">Security</h2>
        <div class="stack" style="gap:6px">
          <span id="tf">Require two-factor for everyone</span>
          <div class="seg glass" role="radiogroup" aria-labelledby="tf" style="width:max-content">
            <button type="button" role="radio" [attr.aria-checked]="!f.twoFactorRequiredAt" (click)="require(false)">Off</button>
            <button type="button" role="radio" [attr.aria-checked]="!!f.twoFactorRequiredAt" (click)="require(true)">On</button>
          </div>
          <span class="mut small">
            @if (f.twoFactorDeadline) {
              Reminders until {{ f.twoFactorDeadline | date: 'd MMM y, HH:mm' }}. After that, people without it can only set it up. New people get seven days from joining.
            } @else {
              People choose for themselves.
            }
          </span>
        </div>
      </section>
    } @else if (!error()) {
      <div class="mut">Loading…</div>
    }
  `,
})
export class OrgSettings {
  /** Admin API client. */
  private readonly api = inject(AdminApi);
  /** Signed-in user (org name and logo in the frame). */
  private readonly auth = inject(AuthService);
  /** Opens dialogs. */
  private readonly overlays = inject(Overlays);
  /** Shows toast messages. */
  private readonly toasts = inject(Toasts);
  /** IANA time zones. */
  protected readonly zones = Intl.supportedValuesOf('timeZone');
  /** The settings being edited; null while loading. */
  protected readonly form = signal<OrgSettingsView | null>(null);
  /** Bumped to show a new logo at once. */
  protected readonly version = signal(Date.now());
  /** True while a request is running (disables buttons). */
  protected readonly busy = signal(false);
  /** Error text to show; null when none. */
  protected readonly error = signal<string | null>(null);

  /** Reads the settings. */
  constructor() {
    void this.run(async () => undefined);
  }

  /**
   * Weekday names.
   * @param f The settings.
   */
  protected days(f: OrgSettingsView): Weekday[] {
    return f.workingDays.map((d) => DAYS[d]);
  }

  /**
   * Changes the working days.
   * @param days Weekday names.
   */
  protected setDays(days: Weekday[]): void {
    this.patch({ workingDays: days.map((d) => DAYS.indexOf(d)) });
  }

  /**
   * Changes the form.
   * @param change The changed fields.
   */
  protected patch(change: Partial<OrgSettingsView>): void {
    this.form.update((f) => f && { ...f, ...change });
  }

  /**
   * Saves name and calendar.
   * @param f The settings.
   */
  protected save(f: OrgSettingsView): Promise<void> {
    return this.run(() => this.api.saveSettings({ name: f.name, timeZone: f.timeZone, workingDays: f.workingDays, holidays: f.holidays }), 'Settings saved.');
  }

  /**
   * Uploads or removes the logo. Unsaved changes in the form stay.
   * @param file The image; null removes.
   */
  protected async logo(file: File | null): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await this.api.saveLogo(file);
      this.version.set(Date.now());
      this.patch({ hasLogo: !!file });
      void this.auth.load();
    } catch (e) {
      this.error.set(problem(e).title);
    } finally {
      this.busy.set(false);
    }
  }

  /**
   * Switches the two-factor rule, after a question.
   * @param required On or off.
   */
  protected require(required: boolean): void {
    if (required === !!this.form()?.twoFactorRequiredAt) return;
    const data: AskData = required
      ? { title: 'Require two-factor?', body: 'Everyone sees a reminder for 7 days. After that, people without two-factor can only open its setup page.', confirm: 'Require it' }
      : { title: 'Make two-factor optional?', body: 'People who already use it keep it.', confirm: 'Make it optional', danger: true };
    this.overlays.openDialog<true, AskData, AskDialog>(AskDialog, data, data.title).closed.subscribe(async (ok) => {
      if (!ok) return;
      this.error.set(null);
      try {
        await this.api.requireTwoFactor(required);
        const s = await this.api.settings();
        this.patch({ twoFactorRequiredAt: s.twoFactorRequiredAt, twoFactorDeadline: s.twoFactorDeadline });
        void this.auth.load();
      } catch (e) {
        this.error.set(problem(e).title);
      }
    });
  }

  /**
   * Runs a change, then reads the settings again.
   * @param call The change.
   * @param done Toast text on success.
   */
  private async run(call: () => Promise<unknown>, done?: string): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await call();
      const s = await this.api.settings();
      // A zone the browser does not list (an old alias) stays selectable.
      if (!this.zones.includes(s.timeZone)) this.zones.unshift(s.timeZone);
      this.form.set(s);
      if (done) {
        this.toasts.show(done);
        void this.auth.load();
      }
    } catch (e) {
      this.error.set(problem(e).title);
    } finally {
      this.busy.set(false);
    }
  }
}
