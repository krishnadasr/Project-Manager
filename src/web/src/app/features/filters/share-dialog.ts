import { DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { problem } from '../../core/api/api';
import { AuthService } from '../../core/auth/auth.service';
import { Avatar } from '../../shared/ui/avatar-badge';
import { Button, Field } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { Toasts } from '../../shared/ui/toast';
import { Person } from '../tickets/tickets.api';
import { FilterView, FiltersApi, filterLink } from './filters.api';

/** What the dialog saves. */
export interface ShareData {
  /** Your filter to change; none = save a new one. */
  view?: FilterView;
  kind: string;
  query: string;
  projects: { id: string; name: string }[];
  /** True when you can create tickets in every project: sharing needs that. */
  canShare: boolean;
}

type Audience = 'me' | 'projects' | 'people';

/** Name of a filter and who can see it. Closes with its id. */
@Component({
  selector: 'app-share-dialog',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Avatar, Button, Field, Icon],
  styles: `
    fieldset { border: 0; margin: 0; padding: 0; }
    legend { padding: 0; }
    .who { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 10px; margin-top: 6px; }
    .who label { position: relative; display: flex; flex-direction: column; gap: 8px; min-height: 124px; padding: 14px; border: 1px solid var(--line); border-radius: 14px; background: var(--field); cursor: pointer; transition: border-color .15s, background .15s; }
    .who label:has(input:checked) { border-color: var(--pri); background: var(--pri-soft); }
    .who label:has(input:focus-visible) { outline: 2px solid var(--pri); outline-offset: 2px; }
    .who label:has(input:disabled) { opacity: .55; cursor: not-allowed; }
    .who input { position: absolute; opacity: 0; width: 1px; height: 1px; }
    .who b { color: var(--ink); }
    .faces { display: flex; align-items: center; min-height: 28px; color: var(--pri); }
    .faces app-avatar { margin-right: -8px; box-shadow: 0 0 0 2px rgb(var(--card-rgb)); }
    .faces app-avatar:last-child { margin-right: 0; }
    .faces .n { margin-left: 14px; font-weight: 600; }
    .list { max-height: 220px; overflow: auto; border: 1px solid var(--line); border-radius: 12px; }
    .list label { display: flex; align-items: center; gap: 10px; min-height: 44px; padding: 4px 12px; cursor: pointer; }
    .list label + label { border-top: 1px solid var(--line); }
    .list label:hover { background: var(--pri-soft); }
    @media (max-width: 640px) {
      .who { grid-template-columns: minmax(0, 1fr); }
      .who label { min-height: 0; flex-direction: row; align-items: center; flex-wrap: wrap; padding: 10px 14px; }
      .who .mut { flex-basis: 100%; }
    }
  `,
  template: `
    <form class="stack" (submit)="$event.preventDefault(); save()">
      <div class="row-wrap">
        <h2 class="grow">{{ data.view ? 'Share this filter' : 'Save this filter' }}</h2>
        <button appButton="icon" type="button" aria-label="Close" (click)="ref.close()"><app-icon name="close" /></button>
      </div>
      <label class="label">Name <input appField cdkFocusInitial maxlength="80" autocomplete="off" placeholder="e.g. Launch blockers" [value]="name()" (input)="name.set($any($event.target).value)" /></label>
      <fieldset>
        <legend class="label">Who can open the link</legend>
        <div class="who">
          <label>
            <input type="radio" name="audience" [checked]="audience() === 'me'" (change)="audience.set('me')" />
            <span class="faces"><app-avatar [name]="me" [size]="28" /></span>
            <b>Only me</b><span class="mut small">Private. The link works for nobody else.</span>
          </label>
          <label>
            <input type="radio" name="audience" [disabled]="!data.canShare" [checked]="audience() === 'projects'" (change)="audience.set('projects')" />
            <span class="faces"><app-icon name="workload" [size]="24" /></span>
            <b>{{ data.projects.length === 1 ? 'Everyone in the project' : 'Everyone in the projects' }}</b><span class="mut small">{{ projectNames }}</span>
          </label>
          <label>
            <input type="radio" name="audience" [disabled]="!data.canShare" [checked]="audience() === 'people'" (change)="pickPeople()" />
            <span class="faces">
              @for (p of picked().slice(0, 4); track p.userId) { <app-avatar [name]="p.name" [size]="28" /> } @empty { <app-icon name="people" [size]="24" /> }
              @if (picked().length > 4) { <span class="n num">+{{ picked().length - 4 }}</span> }
            </span>
            <b>Specific people</b><span class="mut small">{{ picked().length ? picked().length + ' picked' : 'Only the people you pick.' }}</span>
          </label>
        </div>
      </fieldset>
      @if (!data.canShare) {
        <div class="notice">You can keep this filter for yourself. Sharing needs the right to create tickets in each of its projects.</div>
      }
      @if (audience() === 'people') {
        <input appField type="search" aria-label="Find people" placeholder="Find people" autocomplete="off" [value]="find()" (input)="find.set($any($event.target).value)" (keydown.enter)="$event.preventDefault()" />
        <div class="list" role="group" aria-label="People">
          @for (p of found(); track p.userId) {
            <label><input type="checkbox" [checked]="ids().includes(p.userId)" (change)="toggle(p.userId)" /><app-avatar [name]="p.name" [size]="28" aria-hidden="true" />{{ p.name }}</label>
          } @empty {
            <div class="mut" style="padding:12px">{{ people() ? 'Nobody found. Only people who can open one of these projects are listed.' : 'Loading…' }}</div>
          }
        </div>
      }
      @if (audience() !== 'me') {
        <div class="mut small">Everyone sees only tickets from projects they can open themselves.</div>
      }
      @if (error()) {
        <div class="alert" role="alert">{{ error() }}</div>
      }
      <div class="row-wrap" style="justify-content:flex-end">
        <button appButton type="button" (click)="ref.close()">Cancel</button>
        <button appButton="primary" type="submit" [disabled]="busy() || !name().trim() || (audience() === 'people' && !ids().length)">
          @if (audience() !== 'me') { <app-icon name="link" [size]="16" />Save and copy link } @else { Save }
        </button>
      </div>
    </form>
  `,
})
export class ShareDialog {
  /** This dialog. */
  protected readonly ref = inject<DialogRef<string>>(DialogRef);
  /** What to save. */
  protected readonly data = inject<ShareData>(DIALOG_DATA);
  private readonly api = inject(FiltersApi);
  private readonly toasts = inject(Toasts);
  protected readonly me = inject(AuthService).me()?.name ?? '?';
  protected readonly projectNames = this.data.projects.map((p) => p.name).join(', ');
  protected readonly name = signal(this.data.view?.name ?? '');
  protected readonly audience = signal<Audience>(this.data.view?.shared ? 'projects' : this.data.view?.people?.length ? 'people' : 'me');
  /** Picked people. */
  protected readonly ids = signal<string[]>(this.data.view?.people ?? []);
  /** People who can open one of the projects; null while loading. */
  protected readonly people = signal<Person[] | null>(null);
  protected readonly find = signal('');
  protected readonly picked = computed(() => (this.people() ?? []).filter((p) => this.ids().includes(p.userId)));
  protected readonly found = computed(() => (this.people() ?? []).filter((p) => p.name.toLowerCase().includes(this.find().trim().toLowerCase())));
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  /** A filter shared with people shows them at once. */
  constructor() {
    if (this.audience() === 'people') void this.pickPeople();
  }

  /** Switches to "Specific people" and loads who can be picked. */
  protected async pickPeople(): Promise<void> {
    this.audience.set('people');
    if (this.people()) return;
    try {
      this.people.set(await this.api.people(this.data.projects.map((p) => p.id)));
    } catch (e) {
      this.error.set(problem(e).title);
    }
  }

  /**
   * Picks or drops a person.
   * @param id The person.
   */
  protected toggle(id: string): void {
    this.ids.update((l) => (l.includes(id) ? l.filter((x) => x !== id) : [...l, id]));
  }

  /** Saves, copies the link of a shared filter, and closes with the id. */
  protected async save(): Promise<void> {
    const { view, kind, query, projects } = this.data;
    const to = this.audience();
    const body = { name: this.name().trim(), kind, query, projectIds: projects.map((p) => p.id), shared: to === 'projects', people: to === 'people' ? this.ids() : [] };
    this.busy.set(true);
    this.error.set(null);
    try {
      const id = view ? (await this.api.update(view.id, body), view.id) : (await this.api.create(body)).id;
      const copied = to !== 'me' && (await navigator.clipboard.writeText(filterLink(id)).then(() => true, () => false));
      this.toasts.show(copied ? `Saved “${body.name}”. The link is copied.` : `Saved “${body.name}”.`);
      this.ref.close(id);
    } catch (e) {
      this.error.set(problem(e).title);
    } finally {
      this.busy.set(false);
    }
  }
}
