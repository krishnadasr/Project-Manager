import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { problem } from '../../core/api/api';
import { Avatar, Badge } from '../../shared/ui/avatar-badge';
import { Button, Field } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { MultiSelect } from '../../shared/ui/multi-select';
import { Toasts } from '../../shared/ui/toast';
import { PeopleApi, PersonRow, Team } from '../people/people.api';

type Draft = Omit<Team, 'id'> & { id: string | null };

/** Admin console > Teams: create, rename, lead, members, archive (canvas Teams, FR-2.2). */
@Component({
  selector: 'app-teams',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, Avatar, Badge, Button, Field, Icon, MultiSelect],
  styles: `
    .edit { padding: 16px; margin-bottom: 16px; }
    .two { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 12px; }
    .faces { display: flex; align-items: center; gap: 4px; flex-wrap: wrap; }
    @media (max-width: 600px) { .two { grid-template-columns: minmax(0, 1fr); } }
  `,
  template: `
    <div class="page-head">
      <h1 class="grow">Teams</h1>
      <a appButton routerLink="/app/people" [queryParams]="{ view: 'chart' }">Org chart</a>
      <button appButton="primary" type="button" (click)="edit()"><app-icon name="plus" [size]="16" />Create team</button>
    </div>
    @if (draft(); as d) {
      <form class="box edit stack" [attr.aria-label]="d.id ? 'Edit team' : 'New team'" (submit)="$event.preventDefault(); save(d)">
        <div class="two">
          <label class="label">Team name <input appField maxlength="100" [value]="d.name" (input)="patch({ name: $any($event.target).value })" required /></label>
          <label class="label"
            >Lead
            <select appField (change)="patch({ leadUserId: $any($event.target).value || null })">
              <option value="" [selected]="!d.leadUserId">Nobody</option>
              @for (p of people(); track p.userId) {
                <option [value]="p.userId" [selected]="p.userId === d.leadUserId">{{ p.name }}</option>
              }
            </select>
          </label>
        </div>
        <div><app-multi-select label="Members" empty="none" [options]="options()" [value]="d.memberIds" (valueChange)="patch({ memberIds: $event })" /></div>
        <div class="mut small">{{ d.memberIds.length ? names(d) : 'Pick the people in this team. The lead is always a member.' }}</div>
        @if (error()) {
          <div class="alert" role="alert">{{ error() }}</div>
        }
        <div class="row-wrap">
          <button appButton="primary" type="submit" [disabled]="busy()">Save team</button>
          <button appButton type="button" (click)="draft.set(null)">Cancel</button>
        </div>
      </form>
    } @else if (error()) {
      <div class="alert" role="alert">{{ error() }}</div>
    }
    <section class="box" style="overflow-x:auto">
      <table class="table">
        <thead><tr><th>Team</th><th>Lead</th><th>Members</th><th><span class="sr-only">Actions</span></th></tr></thead>
        <tbody>
          @for (t of teams(); track t.id) {
            <tr [class.mut]="t.archived">
              <td><b>{{ t.name }}</b>@if (t.archived) {&ngsp;<app-badge>Archived</app-badge>}</td>
              <td data-label="Lead">{{ nameOf(t.leadUserId) }}</td>
              <td data-label="Members">
                <span class="faces">
                  @for (id of t.memberIds.slice(0, 5); track id) {
                    <app-avatar [name]="nameOf(id)" [size]="26" />
                  }
                  <span class="mut small num">{{ t.memberIds.length }}</span>
                </span>
              </td>
              <td>
                <span class="row-wrap" style="justify-content:flex-end">
                  <button appButton="flat" type="button" [attr.aria-label]="'Edit ' + t.name" (click)="edit(t)">Edit</button>
                  <button appButton="flat" type="button" [attr.aria-label]="(t.archived ? 'Restore ' : 'Archive ') + t.name" (click)="save({ ...t, archived: !t.archived })">{{ t.archived ? 'Restore' : 'Archive' }}</button>
                </span>
              </td>
            </tr>
          } @empty {
            <tr><td colspan="4" class="mut">{{ loaded() ? 'No teams yet. A team can join a project in one step and filters the dashboards.' : 'Loading…' }}</td></tr>
          }
        </tbody>
      </table>
    </section>
  `,
})
export class Teams {
  /** People API client. */
  private readonly api = inject(PeopleApi);
  /** Shows toast messages. */
  private readonly toasts = inject(Toasts);
  /** Every team, archived ones last. */
  protected readonly teams = signal<Team[]>([]);
  /** Active people. */
  protected readonly people = signal<PersonRow[]>([]);
  /** People as choices. */
  protected readonly options = computed(() => this.people().map((p) => ({ value: p.userId, label: p.name })));
  /** The team being edited; id null = new. */
  protected readonly draft = signal<Draft | null>(null);
  /** True after the first load. */
  protected readonly loaded = signal(false);
  /** True while a request is running (disables buttons). */
  protected readonly busy = signal(false);
  /** Error text to show; null when none. */
  protected readonly error = signal<string | null>(null);

  /** Reads teams and people. */
  constructor() {
    void this.load();
  }

  /**
   * Opens the form.
   * @param t The team, or nothing for a new one.
   */
  protected edit(t?: Team): void {
    this.error.set(null);
    // Someone deactivated meanwhile is not offered, and must not block saving the rest.
    const active = new Set(this.people().map((p) => p.userId));
    this.draft.set(t ? { ...t, leadUserId: t.leadUserId && active.has(t.leadUserId) ? t.leadUserId : null, memberIds: t.memberIds.filter((id) => active.has(id)) } : { id: null, name: '', leadUserId: null, memberIds: [], archived: false });
  }

  /**
   * Changes the open form.
   * @param change The changed fields.
   */
  protected patch(change: Partial<Draft>): void {
    this.draft.update((d) => d && { ...d, ...change });
  }

  /**
   * A person's name, or "—".
   * @param id User id.
   */
  protected nameOf(id: string | null): string {
    return this.people().find((p) => p.userId === id)?.name ?? '—';
  }

  /**
   * The picked names.
   * @param d The form.
   */
  protected names(d: Draft): string {
    return d.memberIds.map((id) => this.nameOf(id)).join(', ');
  }

  /**
   * Saves a team.
   * @param d The team.
   */
  protected async save(d: Draft): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await this.api.saveTeam(d);
      this.toasts.show(`${d.name.trim()} saved.`);
      this.draft.set(null);
      await this.load();
    } catch (e) {
      this.error.set(problem(e).title);
    } finally {
      this.busy.set(false);
    }
  }

  /** Reads teams and people. */
  private async load(): Promise<void> {
    try {
      const [teams, people] = await Promise.all([this.api.teams(), this.api.list()]);
      this.people.set(people);
      this.teams.set(teams);
      this.loaded.set(true);
    } catch (e) {
      this.error.set(problem(e).title);
    }
  }
}
