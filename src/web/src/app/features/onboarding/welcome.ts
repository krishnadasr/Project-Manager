import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { problem } from '../../core/api/api';
import { AuthService } from '../../core/auth/auth.service';
import { Button, Field } from '../../shared/ui/button';
import { AuthCard } from '../accounts/auth-card';
import { AdminApi, OrgSettingsView } from '../admin/admin.api';
import { WEEKDAYS } from '../projects/calendar-fields';
import { TEMPLATES } from '../projects/create-project';
import { DataTab } from '../projects/data-tab';
import { ProjectsApi, Template } from '../projects/projects.api';
import { SetupApi } from './setup.api';

/** Step names, in order. */
const STEPS = ['Name your workspace', 'Invite your team', 'First project', 'Bring your tickets'];

/**
 * Splits typed or pasted addresses on commas, semicolons and spaces.
 * @param text The text box.
 */
export function emailsOf(text: string): string[] {
  return [...new Set(text.toLowerCase().split(/[\s,;]+/).filter(Boolean))];
}

/** Setup after sign-up (canvas SignUp, FR-13.2). Every step saves on its own, can be skipped, and has its own link (?step=2) so "Getting started" can open it later. */
@Component({
  selector: 'app-welcome',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [AuthCard, Button, DataTab, Field, RouterLink],
  styles: `
    .track { height: 6px; border-radius: 3px; background: var(--track); }
    .track div { height: 6px; border-radius: 3px; background: var(--pri); transition: width 0.2s; }
    .chips { display: flex; flex-wrap: wrap; gap: 6px; }
    .chip, .tpl { border: 1px solid var(--line); background: var(--field); color: var(--ink); font: inherit; cursor: pointer; }
    .chip { min-height: 36px; padding: 0 12px; border-radius: 999px; }
    .tpls { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 10px; }
    .tpl { display: flex; flex-direction: column; gap: 4px; padding: 12px; text-align: left; border-radius: 12px; }
    :is(.chip, .tpl):is([aria-pressed='true'], [aria-checked='true']) { border-color: var(--pri); background: var(--pri-soft); }
    .foot { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
    ul { margin: 0; padding-left: 18px; }
    @media (max-width: 480px) { .tpls { grid-template-columns: minmax(0, 1fr); } }
  `,
  template: `
    <app-auth-card [style.--w]="n() === 4 ? '720px' : '520px'">
      <div class="stack" style="gap:6px">
        <div class="mut small">Step {{ n() }} of {{ steps.length }}</div>
        <div class="track" role="progressbar" aria-label="Setup" aria-valuemin="1" [attr.aria-valuemax]="steps.length" [attr.aria-valuenow]="n()"><div [style.width.%]="(n() / steps.length) * 100"></div></div>
      </div>
      <h1>{{ steps[n() - 1] }}</h1>

      @switch (n()) {
        @case (1) {
          @if (org(); as o) {
            <form id="step" class="stack" (submit)="$event.preventDefault(); saveOrg(o)">
              <label class="label">Workspace name <input appField maxlength="100" required [value]="o.name" (input)="patch({ name: $any($event.target).value })" /></label>
              <label class="label">Time zone
                <select appField (change)="patch({ timeZone: $any($event.target).value })">
                  @for (z of zones; track z) { <option [value]="z" [selected]="z === o.timeZone">{{ z }}</option> }
                </select>
              </label>
              <div class="label"><span id="wd">Working days</span>
                <div class="chips" role="group" aria-labelledby="wd">
                  @for (d of weekdays; track d.value; let i = $index) {
                    <button type="button" class="chip" [attr.aria-pressed]="o.workingDays.includes((i + 1) % 7)" (click)="toggleDay(o, (i + 1) % 7)">{{ d.short }}</button>
                  }
                </div>
              </div>
            </form>
          } @else if (!error()) { <div class="mut">Loading…</div> }
        }
        @case (2) {
          <form id="step" class="stack" (submit)="$event.preventDefault(); invite()">
            <label class="label">Email addresses <textarea appField rows="3" placeholder="maya@company.com, leo@company.com" [value]="emails()" (input)="emails.set($any($event.target).value)"></textarea>
              <span class="small">Separate them with commas. The Free plan has room for 10 people.</span></label>
            <label class="label">They join as
              <select appField (change)="role.set($any($event.target).value)"><option value="Member">Member: works in projects</option><option value="Guest">Guest: sees only projects they are added to</option></select>
            </label>
            @if (invited().length) { <div class="notice" role="status">Invited: {{ invited().join(', ') }}</div> }
            @if (refused().length) {
              <div class="alert" role="alert"><ul>@for (r of refused(); track r) { <li>{{ r }}</li> }</ul></div>
            }
          </form>
        }
        @case (3) {
          <form id="step" class="stack" (submit)="$event.preventDefault(); createProject()">
            <div class="tpls" role="radiogroup" aria-label="Template">
              @for (t of templates; track t.value) {
                <button type="button" class="tpl" role="radio" [attr.aria-checked]="template() === t.value" (click)="template.set(t.value)"><b>{{ t.name }}</b><span class="mut small">{{ t.hint }}</span></button>
              }
            </div>
            <label class="label">Project name <input appField maxlength="100" placeholder="Mobile app" [value]="projectName()" (input)="projectName.set($any($event.target).value)" /></label>
          </form>
          <div class="notice row-wrap"><span class="grow">Just looking? The sample project has a sprint, tickets, test runs and time to explore. It is marked "Sample" and goes away in one click.</span>
            <button appButton type="button" [disabled]="busy()" (click)="sample()">Try a sample project</button></div>
        }
        @default {
          @if (projectId(); as p) {
            <div class="mut">Have tickets somewhere else? Import a CSV file into your new project. You can also do this later in the project's settings.</div>
            <app-data-tab [projectId]="p" [importOnly]="true" />
          } @else {
            <div class="mut">Tickets are imported into a project. <a routerLink="/app/welcome" [queryParams]="{ step: 3 }">Create one first</a>, or finish and come back later.</div>
          }
        }
      }

      @if (error()) { <div class="alert" role="alert">{{ error() }}</div> }
      <div class="foot">
        @if (n() > 1) { <button appButton type="button" [disabled]="busy()" (click)="go(n() - 1)">Back</button> }
        <span class="grow"></span>
        @if (n() < steps.length) {
          <button appButton="flat" type="button" [disabled]="busy()" (click)="go(n() + 1)">Skip for now</button>
          <button appButton="primary" type="submit" form="step" [disabled]="busy()">{{ n() === 2 ? 'Send invites' : n() === 3 ? 'Create project' : 'Next' }}</button>
        } @else {
          <button appButton="primary" type="button" (click)="finish()">Finish</button>
        }
      </div>
      <a class="small" routerLink="/app/my-day">Leave the setup. "Getting started" on My Day brings you back.</a>
    </app-auth-card>
  `,
})
export class Welcome {
  /** Step from the URL, 1 to 4. */
  readonly step = input<string>();
  private readonly admin = inject(AdminApi);
  private readonly auth = inject(AuthService);
  private readonly projects = inject(ProjectsApi);
  private readonly setup = inject(SetupApi);
  private readonly router = inject(Router);
  protected readonly steps = STEPS;
  protected readonly weekdays = WEEKDAYS;
  protected readonly zones = Intl.supportedValuesOf('timeZone');
  protected readonly templates = TEMPLATES.filter((t) => t.value !== 'Blank');
  protected readonly n = computed(() => Math.min(STEPS.length, Math.max(1, Math.trunc(Number(this.step())) || 1)));
  /** Name and calendar being edited; null while loading. */
  protected readonly org = signal<OrgSettingsView | null>(null);
  protected readonly emails = signal('');
  protected readonly role = signal<'Member' | 'Guest'>('Member');
  protected readonly invited = signal<string[]>([]);
  /** Addresses that were not invited, with the reason. */
  protected readonly refused = signal<string[]>([]);
  protected readonly template = signal<Template>('Scrum');
  protected readonly projectName = signal('');
  /** Project to import into: the one just made, else the first real one. */
  protected readonly projectId = signal<string | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  /** Loads the settings and looks for a project. Only org admins set up a workspace. */
  constructor() {
    if (!this.auth.can('org.admin')) {
      void this.router.navigateByUrl('/app');
      return;
    }
    const here = Intl.DateTimeFormat().resolvedOptions().timeZone;
    this.admin.settings().then(
      // A new workspace starts in the browser's time zone; after the setup is closed the saved one stays.
      (o) => {
        if (!this.zones.includes(o.timeZone)) this.zones.unshift(o.timeZone); // an old alias, as on the other time zone lists
        this.org.set({ ...o, timeZone: this.auth.me()?.setupOpen && this.zones.includes(here) ? here : o.timeZone });
      },
      (e: unknown) => this.error.set(problem(e).title),
    );
    this.projects.list().then((l) => this.projectId.update((id) => id ?? l.find((p) => !p.isSample)?.id ?? null), () => undefined);
  }

  /**
   * Opens a step.
   * @param step Step number.
   */
  protected go(step: number): void {
    this.error.set(null);
    void this.router.navigate(['/app/welcome'], { queryParams: { step } });
  }

  /**
   * Changes the workspace form.
   * @param change The changed fields.
   */
  protected patch(change: Partial<OrgSettingsView>): void {
    this.org.update((o) => o && { ...o, ...change });
  }

  /**
   * Switches a working day.
   * @param o The settings.
   * @param day 0 = Sunday.
   */
  protected toggleDay(o: OrgSettingsView, day: number): void {
    this.patch({ workingDays: o.workingDays.includes(day) ? o.workingDays.filter((d) => d !== day) : [...o.workingDays, day] });
  }

  /**
   * Step 1.
   * @param o The settings.
   */
  protected saveOrg(o: OrgSettingsView): Promise<void> {
    return this.run(async () => {
      await this.admin.saveSettings({ name: o.name, timeZone: o.timeZone, workingDays: o.workingDays, holidays: o.holidays });
      await this.auth.load();
      this.go(2);
    });
  }

  /** Step 2: sends what it can; addresses with a problem stay in the box. */
  protected invite(): Promise<void> {
    return this.run(async () => {
      const list = emailsOf(this.emails());
      if (!list.length) {
        this.error.set('Enter at least one email address, or skip this step.');
        return;
      }
      const failed: { email: string; why: string }[] = [];
      for (const email of list) {
        try {
          await this.setup.invite(email, this.role());
          this.invited.update((l) => [...l, email]);
        } catch (e) {
          failed.push({ email, why: problem(e).title });
        }
      }
      this.refused.set(failed.map((f) => `${f.email}: ${f.why}`));
      this.emails.set(failed.map((f) => f.email).join(', '));
      if (!failed.length) this.go(3);
    });
  }

  /** Step 3: the first project. */
  protected createProject(): Promise<void> {
    return this.run(async () => {
      const name = this.projectName().trim();
      if (!name) {
        this.error.set('Name the project, or skip this step.');
        return;
      }
      const { key } = await this.projects.suggestKey(name);
      const { id } = await this.projects.create({ template: this.template(), name, key, sprintLengthWeeks: 2, estimates: 'PointsAndHours', visibility: 'Org', people: [] });
      this.projectId.set(id);
      this.go(4);
    });
  }

  /** The other way through step 3: demo data. */
  protected sample(): Promise<void> {
    return this.run(async () => {
      await this.setup.createSample();
      await this.router.navigateByUrl('/app/dashboard');
    });
  }

  /** Step 5: My Day. */
  protected finish(): void {
    void this.router.navigateByUrl('/app/my-day');
  }

  /**
   * Runs one save and shows its error.
   * @param work The save.
   */
  private async run(work: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await work();
    } catch (e) {
      this.error.set(problem(e).title);
    } finally {
      this.busy.set(false);
    }
  }
}
