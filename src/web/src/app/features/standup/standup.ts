import { HttpClient } from '@angular/common/http';
import { DialogRef } from '@angular/cdk/dialog';
import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, Injectable, effect, inject, input, output, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { problem } from '../../core/api/api';
import { localToday } from '../../core/api/work';
import { Avatar, Badge } from '../../shared/ui/avatar-badge';
import { Button, Field } from '../../shared/ui/button';
import { Overlays } from '../../shared/ui/overlays';
import { Toasts } from '../../shared/ui/toast';
import { PeopleApi, Team } from '../people/people.api';
import { TicketPanel } from '../tickets/ticket-panel';

export interface StandupText {
  done: string | null;
  next: string | null;
  blockers: string | null;
}

export interface StandupDraft {
  day: string;
  posted: (StandupText & { postedAt: string }) | null;
  draft: StandupText;
}

export interface TeamStandup {
  day: string;
  updates: (StandupText & { userId: string; userName: string; postedAt: string })[];
  missing: { userId: string; name: string }[];
  blockers: { id: string; key: string; title: string; assignee: string | null; blockedReason: string | null; blockedAt: string | null; escalationLevel: number }[];
}

/** FR-9.4 async standup. */
@Injectable({ providedIn: 'root' })
export class StandupApi {
  /** HTTP client for API calls. */
  private readonly http = inject(HttpClient);

  /** My update for today, or a draft from my tickets and time (never private to-dos). */
  draft(): Promise<StandupDraft> {
    return firstValueFrom(this.http.get<StandupDraft>('/api/standup/draft', { params: { today: localToday() } }));
  }
  /**
   * Posts (or replaces) today's update.
   * @param body Done, next, blockers.
   */
  post(body: StandupText): Promise<unknown> {
    return firstValueFrom(this.http.put('/api/standup', body, { params: { today: localToday() } }));
  }
  /**
   * A project's standup for a day.
   * @param projectId The project.
   * @param day yyyy-mm-dd.
   */
  team(projectId: string, day: string, teamId = ''): Promise<TeamStandup> {
    return firstValueFrom(this.http.get<TeamStandup>(`/api/projects/${projectId}/standup`, { params: teamId ? { day, teamId } : { day } }));
  }
}

/**
 * Badge text for an escalated blocker (FR-7.2); null when not escalated.
 * @param level Escalation level.
 */
export function escalationLabel(level: number | undefined): string | null {
  return level ? `Escalated L${level}` : null;
}

/** Today's update, prefilled Done / Next / Blockers, editable: a dialog from My Day, inline on the Standup page (canvas Standup board). */
@Component({
  selector: 'app-standup-dialog',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[class.inline]': 'inline()', '[class.box]': 'inline()' },
  imports: [Button, Field],
  styles: `
    :host { display: flex; flex-direction: column; gap: 12px; padding: 20px; width: min(560px, 100vw - 32px); }
    :host(.inline) { width: auto; padding: 16px; }
    h2 { margin: 0; font-size: 18px; }
  `,
  template: `
    <h2>{{ inline() ? (posted() ? 'My update (posted)' : 'My end-of-day update (drafted)') : 'Today’s update' }}</h2>
    @if (form(); as f) {
      <div class="mut small">Prefilled from your tickets and logged time. Your private to-dos are never used. Edit anything before you post.</div>
      <label class="label">Done <textarea appField rows="4" maxlength="2000" [value]="f.done ?? ''" (input)="patch({ done: $any($event.target).value })"></textarea></label>
      <label class="label">Next <textarea appField rows="3" maxlength="2000" [value]="f.next ?? ''" (input)="patch({ next: $any($event.target).value })"></textarea></label>
      <label class="label">Blockers <textarea appField rows="2" maxlength="2000" [value]="f.blockers ?? ''" (input)="patch({ blockers: $any($event.target).value })"></textarea></label>
      <div class="row-wrap">
        <button appButton="primary" type="button" (click)="post()">{{ posted() ? 'Update' : 'Post' }}</button>
        @if (ref; as r) {
          <button appButton="flat" type="button" (click)="r.close(false)">Cancel</button>
        }
      </div>
    } @else {
      <div class="mut">Loading…</div>
    }
  `,
})
export class StandupDialog {
  /** The dialog; closes with true when posted. */
  protected readonly ref = inject<DialogRef<boolean>>(DialogRef, { optional: true });
  /** Shown inside the Standup page instead of a dialog. */
  readonly inline = input(false);
  /** Inline: fired after posting. */
  readonly saved = output<void>();
  /** Standup API. */
  private readonly api = inject(StandupApi);
  /** Shows toast messages. */
  private readonly toasts = inject(Toasts);
  /** Form values; null while loading. */
  protected readonly form = signal<StandupText | null>(null);
  /** True when today's update was already posted. */
  protected readonly posted = signal(false);

  /** Loads my update or the draft. */
  constructor() {
    this.api.draft().then(
      (d) => {
        this.posted.set(!!d.posted);
        this.form.set(d.posted ?? d.draft);
      },
      (e) => this.toasts.show(problem(e).title),
    );
  }

  /**
   * Changes a field.
   * @param v Changed fields.
   */
  protected patch(v: Partial<StandupText>): void {
    this.form.update((f) => (f ? { ...f, ...v } : f));
  }

  /** Posts and closes. */
  protected async post(): Promise<void> {
    try {
      await this.api.post(this.form()!);
      this.toasts.show('Update posted.');
      this.posted.set(true);
      this.saved.emit();
      this.ref?.close(true);
    } catch (e) {
      this.toasts.show(problem(e).title);
    }
  }
}

/** FR-9.4 Standup page of a project: who posted, who is missing, open blockers; any day by the date picker. */
@Component({
  selector: 'app-standup',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, RouterLink, Avatar, Badge, Field, StandupDialog],
  styles: `
    .grid { display: grid; grid-template-columns: minmax(0, 2fr) minmax(0, 1fr); gap: 14px; align-items: start; }
    .u { padding: 14px 16px; display: grid; grid-template-columns: 32px 1fr; gap: 4px 10px; border-top: 1px solid var(--line); }
    .u:first-of-type { border-top: 0; }
    .u p { margin: 0; white-space: pre-line; overflow-wrap: anywhere; }
    .k { font-size: 12px; color: var(--mut); font-weight: 600; margin-top: 6px; }
    .side { padding: 14px 16px; display: flex; flex-direction: column; gap: 8px; }
    h2 { margin: 0; font-size: 15px; }
    .b { all: unset; box-sizing: border-box; cursor: pointer; display: flex; flex-direction: column; gap: 2px; padding: 8px 0; border-top: 1px solid var(--line); }
    .b:focus-visible { outline: 2px solid var(--pri); outline-offset: 2px; }
    @media (max-width: 760px) { .grid { grid-template-columns: minmax(0, 1fr); } }
  `,
  template: `
    <div class="mut small"><a [routerLink]="['/app/projects', id()]">Board</a> / Standup</div>
    <div class="page-head">
      <h1>Standup</h1>
      <div class="grow"></div>
      @if (teams().length) {
        <select appField aria-label="Team" style="width:auto" (change)="team.set($any($event.target).value)">
          <option value="">All teams</option>
          @for (t of teams(); track t.id) {
            <option [value]="t.id">{{ t.name }}</option>
          }
        </select>
      }
      <label class="label" style="flex-direction:row;align-items:center;gap:8px">Day <input appField type="date" [value]="day()" [max]="today" (change)="day.set($any($event.target).value || today)" /></label>
    </div>
    @if (data(); as d) {
      <div class="grid">
        <div class="stack">
          @if (day() === today) {
            <app-standup-dialog [inline]="true" (saved)="reload()" />
          }
          <section class="box" style="padding:0" aria-label="Updates">
          @for (u of d.updates; track u.userId) {
            <article class="u">
              <app-avatar [name]="u.userName" [size]="32" />
              <div>
                <b>{{ u.userName }}</b><span class="mut small" style="margin-left:8px">{{ u.postedAt | date: 'HH:mm' }}</span>
                @if (u.done) {
                  <div class="k">Done</div>
                  <p>{{ u.done }}</p>
                }
                @if (u.next) {
                  <div class="k">Next</div>
                  <p>{{ u.next }}</p>
                }
                @if (u.blockers) {
                  <div class="k">Blockers</div>
                  <p>{{ u.blockers }}</p>
                }
              </div>
            </article>
          } @empty {
            <div class="stack" style="padding:20px"><b>No updates for {{ d.day | date: 'EEE d MMM' }}.</b><div class="mut">Updates appear here as people post them.</div></div>
          }
        </section>
        </div>
        <div class="stack">
          <section class="box side" aria-labelledby="missing">
            <h2 id="missing">Not posted · {{ d.missing.length }}</h2>
            @for (m of d.missing; track m.userId) {
              <span>{{ m.name }}</span>
            } @empty {
              <span class="mut small">Everyone posted.</span>
            }
          </section>
          <section class="box side" aria-labelledby="blk">
            <h2 id="blk">Blockers · {{ d.blockers.length }}</h2>
            @for (b of d.blockers; track b.id) {
              <button type="button" class="b" (click)="open(b.key)">
                <span><span class="mut small num">{{ b.key }}</span> {{ b.title }}</span>
                <span class="row-wrap" style="gap:6px">
                  <app-badge tone="block">Blocked</app-badge>
                  @if (escalation(b.escalationLevel); as e) {
                    <app-badge [tone]="b.escalationLevel > 1 ? 'block' : 'watch'">{{ e }}</app-badge>
                  }
                  <span class="mut small">{{ b.assignee ?? 'Unassigned' }}</span>
                </span>
                @if (b.blockedReason) {
                  <span class="mut small">“{{ b.blockedReason }}”</span>
                }
              </button>
            } @empty {
              <span class="mut small">Nothing blocked.</span>
            }
          </section>
        </div>
      </div>
    } @else if (error()) {
      <div class="alert" role="alert">{{ error() }}</div>
    } @else {
      <div class="mut">Loading…</div>
    }
  `,
})
export class Standup {
  /** Project id (route param). */
  readonly id = input.required<string>();
  /** Standup API. */
  private readonly api = inject(StandupApi);
  /** Opens dialogs and the ticket panel. */
  private readonly overlays = inject(Overlays);
  /** Today (yyyy-mm-dd). */
  protected readonly today = localToday();
  /** Active teams for the filter. */
  protected readonly teams = signal<Team[]>([]);
  /** Picked team id; '' = everyone. */
  protected readonly team = signal('');
  /** Shown day. */
  protected readonly day = signal(this.today);
  /** The day's standup; null while loading. */
  protected readonly data = signal<TeamStandup | null>(null);
  /** Error text; null when none. */
  protected readonly error = signal<string | null>(null);
  /** Escalation badge text. */
  protected readonly escalation = escalationLabel;

  /** Loads when the project or day changes. */
  constructor() {
    inject(PeopleApi).teams().then((t) => this.teams.set(t.filter((x) => !x.archived)), () => undefined);
    effect(() => void this.load(this.id(), this.day(), this.team()));
  }

  /** Reloads the day after my update is posted. */
  protected reload(): void {
    void this.load(this.id(), this.day(), this.team());
  }

  /**
   * Opens a ticket in the side panel.
   * @param key Ticket key.
   */
  protected open(key: string): void {
    this.overlays.openSidePanel(TicketPanel, { key }, `Ticket ${key}`);
  }

  /**
   * Loads one day.
   * @param projectId The project.
   * @param day yyyy-mm-dd.
   * @param teamId The team, or ''.
   */
  private async load(projectId: string, day: string, teamId: string): Promise<void> {
    try {
      this.data.set(await this.api.team(projectId, day, teamId));
    } catch (e) {
      this.error.set(problem(e).status === 404 ? 'This project doesn’t exist or you don’t have access.' : problem(e).title);
    }
  }
}
