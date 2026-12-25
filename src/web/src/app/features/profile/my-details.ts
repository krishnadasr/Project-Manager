import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { problem } from '../../core/api/api';
import { AuthService } from '../../core/auth/auth.service';
import { Button, Field } from '../../shared/ui/button';
import { Toasts } from '../../shared/ui/toast';
import { PeopleApi } from '../people/people.api';

/** Profile > name, title, skills, weekly capacity and time zone (FR-2.1). */
@Component({
  selector: 'app-my-details',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, RouterLink, Button, Field],
  host: { class: 'box', style: 'padding:16px;display:flex;flex-direction:column;gap:14px' },
  styles: `
    h2 { margin: 0; font-size: 15px; }
    .two { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 12px; }
    @media (max-width: 480px) { .two { grid-template-columns: minmax(0, 1fr); } }
  `,
  template: `
    <div class="row-wrap">
      <h2 id="me" class="grow">Profile</h2>
      @if (auth.can('org.members.view')) {
        <a class="small" [routerLink]="['/app/people', auth.me()?.userId]">See how others see it</a>
      }
    </div>
    <form class="stack" [formGroup]="form" (ngSubmit)="save()" novalidate>
      <div class="two">
        <label class="label">Full name <input appField formControlName="name" maxlength="100" autocomplete="name" required /></label>
        <label class="label">Title <input appField formControlName="title" maxlength="100" placeholder="Backend developer" autocomplete="organization-title" /></label>
        <label class="label">Weekly capacity (hours) <input appField type="number" min="0" max="80" formControlName="weeklyHours" /></label>
        <label class="label"
          >Time zone
          <select appField formControlName="timeZone">
            @for (z of zones; track z) {
              <option [value]="z">{{ z }}</option>
            }
          </select>
        </label>
      </div>
      <label class="label">Skills <input appField formControlName="skills" placeholder="angular, payments, login" /><span class="mut small">Separate them with commas. They help suggest who takes a ticket.</span></label>
      <div class="mut small">{{ auth.me()?.email }}</div>
      @if (error()) {
        <div class="alert" role="alert">{{ error() }}</div>
      }
      <div class="row-wrap"><button appButton="primary" type="submit" [disabled]="busy() || form.pristine">Save profile</button></div>
    </form>
  `,
})
export class MyDetails {
  /** People API client. */
  private readonly api = inject(PeopleApi);
  /** Signed-in user. */
  protected readonly auth = inject(AuthService);
  /** Shows toast messages. */
  private readonly toasts = inject(Toasts);
  /** IANA time zones. */
  protected readonly zones = Intl.supportedValuesOf('timeZone');
  /** True while loading or saving. */
  protected readonly busy = signal(true);
  /** Error text to show; null when none. */
  protected readonly error = signal<string | null>(null);
  /** The fields. */
  protected readonly form = inject(FormBuilder).nonNullable.group({
    name: ['', Validators.required],
    title: [''],
    skills: [''],
    weeklyHours: [40],
    timeZone: [''],
  });

  /** Fills the form from the server. */
  constructor() {
    void this.load();
  }

  /** Reads the profile. */
  private async load(): Promise<void> {
    try {
      const p = await this.api.get(this.auth.me()!.userId);
      // A zone the browser does not list (an old alias) stays selectable.
      if (!this.zones.includes(p.timeZone)) this.zones.unshift(p.timeZone);
      this.form.reset({ name: p.name, title: p.title ?? '', skills: p.skills.join(', '), weeklyHours: p.weeklyHours, timeZone: p.timeZone });
      this.busy.set(false);
    } catch (e) {
      this.error.set(problem(e).title);
    }
  }

  /** Saves the profile. */
  protected async save(): Promise<void> {
    const f = this.form.getRawValue();
    this.busy.set(true);
    this.error.set(null);
    try {
      const skills = f.skills.split(',').map((s) => s.trim()).filter(Boolean);
      await this.api.saveMe({ name: f.name, title: f.title || null, skills, weeklyHours: Math.round(+f.weeklyHours) }, f.timeZone);
      this.toasts.show('Profile saved.');
      await this.auth.load();
      await this.load();
    } catch (e) {
      this.error.set(problem(e).title);
      this.busy.set(false);
    }
  }
}
