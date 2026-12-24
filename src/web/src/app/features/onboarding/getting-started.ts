import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { problem } from '../../core/api/api';
import { AuthService } from '../../core/auth/auth.service';
import { Button } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { SetupApi, SetupEvent } from './setup.api';

const ITEMS: { event: SetupEvent; label: string; link: string; step?: number }[] = [
  { event: 'org_named', label: 'Name your workspace', link: '/app/welcome', step: 1 },
  { event: 'invite_sent', label: 'Invite your team', link: '/app/welcome', step: 2 },
  { event: 'first_project_created', label: 'Create your first project', link: '/app/welcome', step: 3 },
  { event: 'first_ticket_created', label: 'Create or import tickets', link: '/app/welcome', step: 4 },
];

/** "Getting started" checklist (FR-13.2): picks the setup up where it was left. Shows to org admins until they close it. */
@Component({
  selector: 'app-getting-started',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Button, Icon, RouterLink],
  styles: `
    section { padding: 16px; margin-bottom: 16px; display: grid; gap: 12px; }
    h2 { margin: 0; font-size: 15px; }
    ul { list-style: none; margin: 0; padding: 0; display: grid; grid-template-columns: repeat(auto-fit, minmax(220px, 1fr)); gap: 4px 16px; }
    li { display: flex; align-items: center; gap: 8px; min-height: 36px; }
    .o { width: 18px; height: 18px; border-radius: 50%; border: 1.5px solid var(--mut); display: inline-grid; place-items: center; box-sizing: border-box; flex: none; }
    .o.done { background: var(--ok); border-color: var(--ok); color: var(--on-block); }
  `,
  template: `
    @if (events(); as done) {
      <section class="box" aria-labelledby="gs">
        <div class="row-wrap">
          <h2 id="gs" class="grow">Getting started <span class="mut small num">{{ count() }} of {{ items.length }}</span></h2>
          <button appButton="flat" type="button" (click)="close()">{{ count() === items.length ? 'Done, close' : 'Hide' }}</button>
        </div>
        <ul>
          @for (i of items; track i.event) {
            <li>
              <span class="o" [class.done]="done.includes(i.event)">@if (done.includes(i.event)) { <app-icon name="check" [size]="12" /> }</span>
              @if (done.includes(i.event)) { <span class="mut">{{ i.label }} <span class="sr-only">(done)</span></span> } @else { <a [routerLink]="i.link" [queryParams]="{ step: i.step }">{{ i.label }}</a> }
            </li>
          }
        </ul>
        @if (!done.includes('sample_deleted')) {
          <div class="row-wrap small"><span class="mut">Want to see it filled first?</span><button appButton type="button" [disabled]="busy()" (click)="sample()">Open the sample project</button></div>
        }
        @if (error()) { <div class="alert" role="alert">{{ error() }}</div> }
      </section>
    }
  `,
})
export class GettingStarted {
  private readonly api = inject(SetupApi);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  protected readonly items = ITEMS;
  /** Events reached; null = the card is hidden. */
  protected readonly events = signal<SetupEvent[] | null>(null);
  protected readonly count = computed(() => ITEMS.filter((i) => this.events()?.includes(i.event)).length);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  /** Loads the checklist when the user can still use it. */
  constructor() {
    if (this.auth.me()?.setupOpen) this.api.state().then((s) => this.events.set(s.open ? s.events : null), () => undefined);
  }

  /** Closes the card for good. */
  protected async close(): Promise<void> {
    try {
      await this.api.close();
      this.events.set(null);
      await this.auth.load();
    } catch (e) {
      this.error.set(problem(e).title);
    }
  }

  /** Creates the sample when needed and opens its board. */
  protected async sample(): Promise<void> {
    this.busy.set(true);
    try {
      const { id } = await this.api.createSample();
      await this.router.navigate(['/app/projects', id]);
    } catch (e) {
      this.error.set(problem(e).title);
    } finally {
      this.busy.set(false);
    }
  }
}
