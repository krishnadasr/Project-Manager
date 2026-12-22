import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { problem } from '../../core/api/api';
import { AuthService, ROLE_LABEL } from '../../core/auth/auth.service';
import { Avatar, Badge } from '../../shared/ui/avatar-badge';
import { Button } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { Overlays } from '../../shared/ui/overlays';
import { TicketPanel } from '../tickets/ticket-panel';
import { PeopleApi, PersonProfile, PersonWork } from './people.api';

/** One person: who they are, their team, capacity, open tickets and recent changes (FR-2.1). */
@Component({
  selector: 'app-person',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, RouterLink, Avatar, Badge, Button, Icon],
  styles: `
    .head { display: flex; flex-wrap: wrap; align-items: center; gap: 16px; padding: 20px; margin: 10px 0 16px; }
    .head h1 { margin: 0; }
    .grid { display: grid; grid-template-columns: 300px minmax(0, 1fr); gap: 16px; align-items: start; }
    .sec { padding: 16px; display: flex; flex-direction: column; gap: 10px; }
    h2 { margin: 0; font-size: 15px; }
    dl { display: grid; grid-template-columns: 110px minmax(0, 1fr); gap: 8px 12px; margin: 0; }
    dt { color: var(--mut); } dd { margin: 0; overflow-wrap: anywhere; }
    .tags { display: flex; flex-wrap: wrap; gap: 6px; }
    .row { all: unset; box-sizing: border-box; display: flex; align-items: center; gap: 10px; width: 100%; padding: 8px 10px; border-radius: 12px; cursor: pointer; }
    .row:hover { background: var(--pri-soft); }
    .row:focus-visible { outline: 2px solid var(--pri); outline-offset: -2px; }
    .key { font-weight: 600; color: var(--link); min-width: 64px; }
    .t { flex-grow: 1; min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    @media (max-width: 900px) { .grid { grid-template-columns: minmax(0, 1fr); } }
  `,
  template: `
    <div class="mut small"><a routerLink="/app/people">People</a>@if (person(); as p) { / {{ p.name }} }</div>
    @if (error()) {
      <div class="alert" role="alert">{{ error() }}</div>
    } @else if (person(); as p) {
      <section class="box head">
        <app-avatar [name]="p.name" [size]="64" />
        <div class="grow">
          <h1>{{ p.name }}</h1>
          <div class="mut">{{ p.title || label[p.role] }}</div>
          <div class="row-wrap" style="margin-top:6px">
            @if (!p.active) {
              <app-badge tone="late">Deactivated</app-badge>
            } @else if (p.onLeave) {
              <app-badge tone="watch">On leave</app-badge>
            }
          </div>
        </div>
        @if (me()) {
          <a appButton routerLink="/app/profile"><app-icon name="edit" [size]="16" />Edit my profile</a>
        }
      </section>
      <div class="grid">
        <div class="stack" style="gap:16px">
          <section class="box sec" aria-label="Details">
            <h2>Details</h2>
            <dl>
              <dt>Email</dt><dd>{{ p.email }}</dd>
              <dt>Org role</dt><dd>{{ label[p.role] }}</dd>
              <dt>Teams</dt><dd>@for (t of p.teams; track t.id) {<div>{{ t.name }}{{ t.lead ? ' (lead)' : '' }}</div>} @empty {No team}</dd>
              <dt>Manager</dt><dd>@if (p.manager; as m) {<a [routerLink]="['/app/people', m.userId]">{{ m.name }}</a>} @else {Nobody}</dd>
              @if (p.reports.length) {
                <dt>Reports</dt><dd>@for (r of p.reports; track r.userId) {<div><a [routerLink]="['/app/people', r.userId]">{{ r.name }}</a></div>}</dd>
              }
              <dt>Time zone</dt><dd>{{ p.timeZone }}</dd>
              <dt>Capacity</dt><dd class="num">{{ p.weeklyHours }} h a week</dd>
              <dt>Joined</dt><dd>{{ p.joinedAt | date: 'd MMM y' }}</dd>
            </dl>
          </section>
          <section class="box sec" aria-label="Skills">
            <h2>Skills</h2>
            <div class="tags">
              @for (s of p.skills; track s) {
                <app-badge>{{ s }}</app-badge>
              } @empty {
                <span class="mut small">{{ me() ? 'Add your skills in your profile. They help suggest tickets.' : 'No skills added yet.' }}</span>
              }
            </div>
          </section>
          @if (p.timeOff?.length) {
            <section class="box sec" aria-label="Time off">
              <h2>Time off</h2>
              @for (t of p.timeOff; track t.startDate) {
                <div>{{ t.startDate | date: 'd MMM' }}@if (t.endDate !== t.startDate) { – {{ t.endDate | date: 'd MMM' }}}{{ t.halfDay ? ' · half days' : '' }}</div>
              }
            </section>
          }
        </div>
        <div class="stack" style="gap:16px">
          <section class="box sec" aria-label="Current work">
            <h2>Current work</h2>
            <div>
              @for (t of work()?.open; track t.id) {
                <button type="button" class="row" (click)="open(t.key)">
                  <span class="key num">{{ t.key }}</span><span class="t">{{ t.title }}</span>
                  @if (t.blockedAt) { <app-badge tone="block">Blocked</app-badge> }
                  @if (t.dueDate) { <span class="mut small num">{{ t.dueDate | date: 'd MMM' }}</span> }
                </button>
              } @empty {
                <span class="mut small">{{ work() ? 'No open tickets in projects you can see.' : 'Loading…' }}</span>
              }
            </div>
          </section>
          <section class="box sec" aria-label="Recent activity">
            <h2>Recent activity</h2>
            <div>
              @for (a of work()?.recent; track $index) {
                <button type="button" class="row" (click)="open(a.key)">
                  <span class="key num">{{ a.key }}</span><span class="t">{{ did(a) }} <span class="mut">{{ a.title }}</span></span>
                  <span class="mut small num">{{ a.at | date: 'd MMM, HH:mm' }}</span>
                </button>
              } @empty {
                <span class="mut small">{{ work() ? 'Nothing yet in projects you can see.' : 'Loading…' }}</span>
              }
            </div>
          </section>
        </div>
      </div>
    } @else {
      <div class="mut">Loading…</div>
    }
  `,
})
export class Person {
  /** User id (route param). */
  readonly id = input.required<string>();
  /** People API client. */
  private readonly api = inject(PeopleApi);
  /** Signed-in user. */
  private readonly auth = inject(AuthService);
  /** Opens the ticket panel. */
  private readonly overlays = inject(Overlays);
  /** Org role labels. */
  protected readonly label = ROLE_LABEL;
  /** The profile; null while loading. */
  protected readonly person = signal<PersonProfile | null>(null);
  /** Tickets and activity; null while loading. */
  protected readonly work = signal<PersonWork | null>(null);
  /** Error text to show; null when none. */
  protected readonly error = signal<string | null>(null);
  /** True on the user's own page. */
  protected readonly me = computed(() => this.id() === this.auth.me()?.userId);

  /** Loads whenever the person changes. */
  constructor() {
    effect(() => void this.load(this.id()));
  }

  /**
   * "changed status, assignee" or "created".
   * @param a The activity entry.
   */
  protected did(a: PersonWork['recent'][number]): string {
    return a.kind === 'Created' ? 'created' : a.fields.length ? `changed ${a.fields.join(', ').toLowerCase()}` : 'changed';
  }

  /**
   * Opens a ticket in the side panel.
   * @param key Ticket key.
   */
  protected open(key: string): void {
    this.overlays.openSidePanel(TicketPanel, { key }, `Ticket ${key}`);
  }

  /**
   * Reads the profile, then the work.
   * @param id The person.
   */
  private async load(id: string): Promise<void> {
    this.person.set(null);
    this.work.set(null);
    try {
      const p = await this.api.get(id);
      if (id !== this.id()) return;
      this.person.set(p);
      this.error.set(null);
      this.work.set(await this.api.work(id).catch(() => ({ open: [], recent: [] })));
    } catch (e) {
      this.error.set(problem(e).status === 404 ? 'This person is not in your organization.' : problem(e).title);
    }
  }
}
