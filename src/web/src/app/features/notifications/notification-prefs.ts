import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { problem } from '../../core/api/api';
import { Channel, NotificationPrefs, NotificationsService } from '../../core/notifications/notifications.service';
import { Button, Field } from '../../shared/ui/button';
import { Toasts } from '../../shared/ui/toast';

/** Grid columns. */
const CHANNELS: { id: Channel; label: string }[] = [
  { id: 'InApp', label: 'In app' },
  { id: 'Email', label: 'Email now' },
  { id: 'Digest', label: 'Daily digest' },
];

/** Day picker, Monday first (0 = Sunday on the server). */
const DAYS = [1, 2, 3, 4, 5, 6, 0].map((d) => ({ d, label: ['Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat'][d] }));

/**
 * The "Kind.Channel" keys that are on.
 * @param p The settings.
 */
export function enabledKeys(p: NotificationPrefs): string[] {
  return p.kinds.flatMap((k) => k.on.map((c) => `${k.kind}.${c}`));
}

/** Profile → Notifications (FR-10.3): event × channel grid, digest days and the standup prompt time. */
@Component({
  selector: 'app-notification-prefs',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Button, Field],
  styles: `
    :host { padding: 16px; display: flex; flex-direction: column; gap: 14px; }
    h2 { margin: 0; font-size: 15px; }
    .grid { overflow-x: auto; }
    table { border-collapse: collapse; width: 100%; font-size: 14px; }
    th, td { padding: 8px 6px; border-top: 1px solid var(--line); text-align: center; }
    th:first-child, td:first-child { text-align: left; }
    thead th { border-top: 0; font-weight: 600; font-size: 12px; color: var(--mut); }
    input[type='checkbox'] { width: 18px; height: 18px; accent-color: var(--pri); }
    .days { display: flex; flex-wrap: wrap; gap: 6px; }
    .days label { display: inline-flex; gap: 4px; align-items: center; padding: 4px 8px; border: 1px solid var(--line); border-radius: var(--r-sm, 8px); }
  `,
  template: `
    <h2 id="notif">Notifications</h2>
    @if (prefs(); as p) {
      <div class="grid">
        <table aria-labelledby="notif">
          <thead>
            <tr>
              <th scope="col">Event</th>
              @for (c of channels; track c.id) {
                <th scope="col">{{ c.label }}</th>
              }
            </tr>
          </thead>
          <tbody>
            @for (k of p.kinds; track k.kind) {
              <tr>
                <th scope="row" style="font-weight:400">{{ k.label }}</th>
                @for (c of channels; track c.id) {
                  <td>
                    @if (k.channels.includes(c.id)) {
                      <input type="checkbox" [checked]="k.on.includes(c.id)" (change)="toggle(k.kind, c.id)" [attr.aria-label]="k.label + ': ' + c.label" />
                    } @else {
                      <span class="mut" aria-hidden="true">—</span>
                    }
                  </td>
                }
              </tr>
            }
          </tbody>
        </table>
      </div>
      <div class="stack" style="gap:6px">
        <span class="mut small" id="days">Working days (digest and reminders; time zone {{ p.timeZone }})</span>
        <div class="days" role="group" aria-labelledby="days">
          @for (d of days; track d.d) {
            <label><input type="checkbox" [checked]="p.workingDays.includes(d.d)" (change)="toggleDay(d.d)" />{{ d.label }}</label>
          }
        </div>
      </div>
      <label class="label" style="max-width:220px"
        >End-of-day standup prompt
        <input appField type="time" [value]="(p.standupAt ?? '').slice(0, 5)" (change)="setStandup($any($event.target).value)" />
      </label>
      <div class="row-wrap">
        <button appButton="primary" type="button" [disabled]="!dirty()" (click)="save()">Save</button>
        <span class="mut small">The digest arrives at 08:00 on working days, only when something happened.</span>
      </div>
    } @else {
      <div class="mut">Loading…</div>
    }
  `,
})
export class NotificationPrefsCard {
  /** Notification API. */
  private readonly svc = inject(NotificationsService);
  /** Shows toast messages. */
  private readonly toasts = inject(Toasts);
  /** Current (edited) settings; null while loading. */
  protected readonly prefs = signal<NotificationPrefs | null>(null);
  /** True when there are unsaved changes. */
  protected readonly dirty = signal(false);
  /** Grid columns. */
  protected readonly channels = CHANNELS;
  /** Day options. */
  protected readonly days = DAYS;

  /** Loads the settings. */
  constructor() {
    this.svc.prefs().then(
      (p) => this.prefs.set(p),
      (e) => this.toasts.show(problem(e).title),
    );
  }

  /**
   * Flips one cell.
   * @param kind The event.
   * @param c The channel.
   */
  protected toggle(kind: string, c: Channel): void {
    this.edit((p) => ({
      ...p,
      kinds: p.kinds.map((k) => (k.kind !== kind ? k : { ...k, on: k.on.includes(c) ? k.on.filter((x) => x !== c) : [...k.on, c] })),
    }));
  }

  /**
   * Flips a working day.
   * @param d 0 = Sunday … 6 = Saturday.
   */
  protected toggleDay(d: number): void {
    this.edit((p) => ({ ...p, workingDays: p.workingDays.includes(d) ? p.workingDays.filter((x) => x !== d) : [...p.workingDays, d] }));
  }

  /**
   * Sets the standup prompt time.
   * @param value "HH:mm", or empty for off.
   */
  protected setStandup(value: string): void {
    this.edit((p) => ({ ...p, standupAt: value ? `${value}:00` : null }));
  }

  /** Saves. */
  protected async save(): Promise<void> {
    const p = this.prefs()!;
    try {
      this.prefs.set(await this.svc.savePrefs(enabledKeys(p), p.workingDays, p.standupAt));
      this.dirty.set(false);
      this.toasts.show('Notification settings saved.');
    } catch (e) {
      this.toasts.show(problem(e).title);
    }
  }

  /**
   * Applies a change and marks the form dirty.
   * @param f The change.
   */
  private edit(f: (p: NotificationPrefs) => NotificationPrefs): void {
    this.prefs.update((p) => (p ? f(p) : p));
    this.dirty.set(true);
  }
}
