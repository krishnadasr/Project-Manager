import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { problem } from '../../core/api/api';
import { MyDay as Day, WorkApi, WorkItem, localToday } from '../../core/api/work';
import { Badge } from '../../shared/ui/avatar-badge';
import { Button } from '../../shared/ui/button';
import { Tone } from '../../shared/ui/card';
import { Overlays } from '../../shared/ui/overlays';
import { TicketPanel } from '../tickets/ticket-panel';

interface Section {
  id: keyof Day;
  title: string;
  tag: string;
  tone: Tone | undefined;
  empty: string;
}

/** One day in milliseconds. */
const DAY = 86_400_000;

/** My Day sections in display order. */
const SECTIONS: Section[] = [
  { id: 'blocked', title: 'Blocked', tag: 'Blocked', tone: 'block', empty: 'Nothing of yours is blocked.' },
  { id: 'due', title: 'Due today', tag: 'Due', tone: 'late', empty: 'Nothing due today.' },
  { id: 'inReview', title: 'In review', tag: 'Review', tone: 'watch', empty: 'Nothing waiting in review.' },
  { id: 'readyForQa', title: 'Ready for QA', tag: 'QA', tone: 'pri', empty: 'Nothing waiting for QA.' },
  { id: 'open', title: 'My open tickets', tag: 'Ticket', tone: undefined, empty: 'No other open tickets.' },
];

/** Canvas MyDay + MobileMyDay (FR-7, FR-9.1): home for Developers and Testers. */
@Component({
  selector: 'app-my-day',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, RouterLink, Badge, Button],
  styles: `
    .sections { display: grid; gap: 14px; }
    .sec { padding: 6px 0; }
    .sec h2 { font-size: 15px; margin: 8px 16px; }
    .item { all: unset; box-sizing: border-box; width: 100%; display: grid; grid-template-columns: 74px 1fr; gap: 10px; align-items: start; padding: 10px 16px; border-top: 1px solid var(--line); cursor: pointer; }
    .item:hover { background: var(--pri-soft); }
    .item:focus-visible { outline: 2px solid var(--pri); outline-offset: -2px; }
    .title { font-weight: 600; }
    .late { color: var(--block); font-weight: 600; }
    .empty { padding: 4px 16px 10px; }
  `,
  template: `
    <div class="mut small">{{ now | date: 'EEEE, d MMMM' }}</div>
    <div class="page-head">
      <h1>My Day</h1>
      <div class="grow"></div>
      <span class="mut small">{{ total() }} open</span>
    </div>
    @if (error()) {
      <div class="alert" role="alert">{{ error() }}</div>
    } @else if (day(); as d) {
      @if (total() === 0 && d.readyForQa.length === 0) {
        <section class="box stack" style="padding:20px">
          <b>Nothing assigned to you.</b>
          <div class="mut">Tickets assigned to you, blocked work and QA requests show up here.</div>
          <a appButton routerLink="/app/board" style="align-self:start">Open a board</a>
        </section>
      } @else {
        <div class="sections">
          @for (s of sections(); track s.id) {
            <section class="box sec" [attr.aria-label]="s.title">
              <h2>{{ s.title }} · <span class="num">{{ d[s.id].length }}</span></h2>
              @for (t of d[s.id]; track t.id) {
                <button type="button" class="item" (click)="open(t)">
                  <span><app-badge [tone]="s.tone">{{ s.tag }}</app-badge></span>
                  <span>
                    <span class="mut small num">{{ t.key }}&nbsp;</span><span class="title">{{ t.title }}</span>
                    <span class="mut small"><br />{{ t.projectName }} · {{ t.status }}</span>
                    <span class="small"><br />{{ meta(t) }}</span>
                  </span>
                </button>
              } @empty {
                <div class="mut small empty">{{ s.empty }}</div>
              }
            </section>
          }
        </div>
      }
      <div class="later" style="margin-top:12px">Private to-dos, reviews asked of you, mentions and This week / Later come in January.</div>
    } @else {
      <div class="mut">Loading…</div>
    }
  `,
})
export class MyDay {
  /** My Day and Pulse API client. */
  private readonly api = inject(WorkApi);
  /** Opens dialogs and side panels. */
  private readonly overlays = inject(Overlays);
  /** Page load time, for the date line. */
  protected readonly now = new Date();
  /** Loaded My Day; null while loading. */
  protected readonly day = signal<Day | null>(null);
  /** Error text to show; null when none. */
  protected readonly error = signal<string | null>(null);
  /** Open tickets assigned to me (QA list not counted). */
  protected readonly total = computed(() => {
    const d = this.day();
    return d ? d.blocked.length + d.due.length + d.inReview.length + d.open.length : 0;
  });
  /** Ready for QA only for people who test somewhere (the server sends it empty otherwise). */
  protected readonly sections = computed(() => SECTIONS.filter((s) => s.id !== 'readyForQa' || (this.day()?.readyForQa.length ?? 0) > 0));

  /** Loads My Day. */
  constructor() {
    void this.load();
  }

  /**
   * Row meta line: blocked days and reason, due date, points, high priority.
   * @param t The ticket.
   */
  protected meta(t: WorkItem): string {
    const parts: string[] = [];
    if (t.blockedReason) {
      const days = Math.floor((Date.now() - Date.parse(t.blockedAt ?? '')) / DAY) || 0;
      parts.push(`${days ? `Blocked ${days} d` : 'Blocked today'}: ${t.blockedReason}`);
    }
    if (t.dueDate) {
      const today = localToday();
      parts.push(t.dueDate < today ? `${(Date.parse(today) - Date.parse(t.dueDate)) / DAY} d late` : t.dueDate === today ? 'Due today' : `Due ${t.dueDate}`);
    }
    if (t.points != null) parts.push(`${t.points} pts`);
    if (t.priority === 'High' || t.priority === 'Urgent') parts.push(t.priority);
    return parts.join(' · ');
  }

  /**
   * Opens the ticket side panel; reloads when it closes.
   * @param t The ticket.
   */
  protected open(t: WorkItem): void {
    this.overlays.openSidePanel(TicketPanel, { key: t.key }, `Ticket ${t.key}`).closed.subscribe(() => void this.load());
  }

  /** Loads My Day. */
  private async load(): Promise<void> {
    try {
      this.day.set(await this.api.myDay());
    } catch (e) {
      this.error.set(problem(e).title);
    }
  }
}
