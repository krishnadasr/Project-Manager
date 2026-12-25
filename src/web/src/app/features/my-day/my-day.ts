import { CdkDrag, CdkDragDrop, CdkDropList, CdkDropListGroup } from '@angular/cdk/drag-drop';
import { CdkMenu, CdkMenuItem, CdkMenuTrigger } from '@angular/cdk/menu';
import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { problem } from '../../core/api/api';
import { Bucket, DayItem, DayKind, MyDay as Day, WorkApi, localToday } from '../../core/api/work';
import { AuthService } from '../../core/auth/auth.service';
import { NotificationsService } from '../../core/notifications/notifications.service';
import { ask } from '../../shared/ui/ask-dialog';
import { Badge } from '../../shared/ui/avatar-badge';
import { Button, Field } from '../../shared/ui/button';
import { Tone } from '../../shared/ui/card';
import { Icon } from '../../shared/ui/icon';
import { Overlays } from '../../shared/ui/overlays';
import { Toasts } from '../../shared/ui/toast';
import { TicketPanel } from '../tickets/ticket-panel';
import { TicketsApi } from '../tickets/tickets.api';
import { GettingStarted } from '../onboarding/getting-started';
import { StandupApi, StandupDialog } from '../standup/standup';

/** One day in milliseconds. */
const DAY = 86_400_000;

/** Buckets in display order (FR-9.3). */
export const BUCKETS: { id: Bucket; title: string; empty: string }[] = [
  { id: 'Today', title: 'Today', empty: 'Nothing planned for today. Drag work here or use an item’s menu.' },
  { id: 'ThisWeek', title: 'This week', empty: 'Nothing else this week.' },
  { id: 'Later', title: 'Later', empty: 'Nothing for later.' },
];

/** Badge per item kind. */
const TAGS: Record<DayKind, { tag: string; tone: Tone | undefined }> = {
  Ticket: { tag: 'Ticket', tone: undefined },
  Review: { tag: 'Review', tone: 'watch' },
  Qa: { tag: 'QA', tone: 'pri' },
  Mention: { tag: 'Mention', tone: 'pri' },
  Todo: { tag: 'To-do', tone: undefined },
};

/**
 * Row meta line: blocked days and reason, due date, points, high priority, mention text.
 * @param t The item.
 * @param today Today (yyyy-mm-dd).
 */
export function itemMeta(t: DayItem, today = localToday()): string {
  const parts: string[] = [];
  if (t.blockedReason) {
    const days = Math.floor((Date.now() - Date.parse(t.blockedAt ?? '')) / DAY) || 0;
    parts.push(`${days ? `Blocked ${days} d` : 'Blocked today'}: ${t.blockedReason}`);
  }
  if (t.dueDate) {
    parts.push(t.dueDate < today ? `${(Date.parse(today) - Date.parse(t.dueDate)) / DAY} d late` : t.dueDate === today ? 'Due today' : `Due ${t.dueDate}`);
  }
  if (t.points != null) parts.push(`${t.points} pts`);
  if (t.kind !== 'Mention' && t.kind !== 'Todo' && (t.priority === 'High' || t.priority === 'Urgent')) parts.push(t.priority);
  if (t.text) parts.push(t.text);
  return parts.join(' · ');
}

/** Canvas MyDay + MobileMyDay (FR-9): one ranked list in Today / This week / Later, with pins, private to-dos and swipe actions on phones. */
@Component({
  selector: 'app-my-day',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, RouterLink, CdkDropListGroup, CdkDropList, CdkDrag, CdkMenu, CdkMenuItem, CdkMenuTrigger, Badge, Button, Field, GettingStarted, Icon],
  styles: `
    .buckets { display: grid; grid-template-columns: minmax(0, 1fr); gap: 14px; }
    .sec { padding: 6px 0; }
    .sec h2 { font-size: 15px; margin: 8px 16px; }
    .list { min-height: 44px; }
    .swipe { display: flex; border-top: 1px solid var(--line); background: var(--card); }
    .row { flex: 0 0 100%; display: grid; grid-template-columns: 74px minmax(0, 1fr) auto; gap: 10px; align-items: start; padding: 10px 12px 10px 16px; box-sizing: border-box; }
    .open { all: unset; cursor: pointer; min-width: 0; min-height: 24px; overflow-wrap: anywhere; }
    .open:focus-visible, .row:focus-within { outline: 2px solid var(--pri); outline-offset: -2px; }
    .title { font-weight: 600; }
    .tools { display: flex; gap: 2px; }
    .pin { color: var(--sand-ink); }
    .acts { display: none; }
    .empty { padding: 4px 16px 10px; }
    .todo { display: flex; flex-wrap: wrap; gap: 8px; padding: 12px 16px; }
    .todo input { flex: 1 1 220px; width: auto; min-width: 0; }
    .todo input[type=date] { flex: 0 1 170px; }
    .cdk-drag-preview { box-shadow: var(--shadow); border-radius: 12px; }
    .cdk-drag-placeholder { opacity: 0.4; }
    /* Phones: swipe a row left to reveal Done and Move (scroll snap, no script). */
    @media (max-width: 640px) {
      .swipe { overflow-x: auto; scroll-snap-type: x mandatory; scrollbar-width: none; }
      .swipe::-webkit-scrollbar { display: none; }
      .row { scroll-snap-align: start; grid-template-columns: 64px minmax(0, 1fr) auto; padding-left: 12px; }
      .acts { display: flex; flex: 0 0 auto; scroll-snap-align: end; }
      .acts button { all: unset; cursor: pointer; width: 76px; display: grid; place-items: center; font-size: 13px; font-weight: 600; color: var(--on-block); }
      .acts .done { background: var(--ok); }
      .acts .move { background: var(--pri); }
      .acts button:focus-visible { outline: 2px solid var(--ink); outline-offset: -3px; }
    }
  `,
  template: `
    <div class="mut small">{{ now | date: 'EEEE, d MMMM' }}</div>
    <div class="page-head">
      <h1>My Day</h1>
      <div class="grow"></div>
      <span class="mut small">{{ items().length }} item{{ items().length === 1 ? '' : 's' }}</span>
      <button appButton type="button" (click)="writeUpdate()">{{ posted() ? 'Edit today’s update' : 'Write today’s update' }}</button>
    </div>
    <app-getting-started />
    @if (standupDue()) {
      <div class="notice row-wrap" role="status" style="margin-bottom:14px">
        <span class="grow">End of day: post your standup. It’s prefilled from today’s tickets and time.</span>
        <button appButton="primary" type="button" (click)="writeUpdate()">Write update</button>
      </div>
    }
    @if (error()) {
      <div class="alert" role="alert">{{ error() }}</div>
    } @else if (day()) {
      <form class="box todo" aria-label="New private to-do" (submit)="$event.preventDefault(); addTodo(todoTitle, todoDue)">
        <input appField #todoTitle class="grow" aria-label="Private to-do" maxlength="300" placeholder="Add a private to-do (only you see it)" />
        <input appField #todoDue type="date" aria-label="To-do due date" />
        <button appButton type="submit"><app-icon name="plus" [size]="16" />Add</button>
      </form>
      @if (!items().length) {
        <section class="box stack" style="padding:20px;margin-top:14px">
          <b>Nothing on your plate.</b>
          <div class="mut">Tickets assigned to you, reviews asked of you, unread mentions and your to-dos show up here.</div>
          <a appButton routerLink="/app/board" style="align-self:start">Open a board</a>
        </section>
      } @else {
        <div class="buckets" cdkDropListGroup style="margin-top:14px">
          @for (b of buckets; track b.id) {
            <section class="box sec" [attr.aria-label]="b.title">
              <h2>{{ b.title }} · <span class="num">{{ inBucket(b.id).length }}</span></h2>
              <div class="list" cdkDropList [cdkDropListData]="b.id" (cdkDropListDropped)="drop($event)">
                @for (t of inBucket(b.id); track t.id) {
                  <div class="swipe" cdkDrag [cdkDragData]="t" [cdkDragDisabled]="narrow">
                    <div class="row">
                      <span><app-badge [tone]="tags[t.kind].tone">{{ tags[t.kind].tag }}</app-badge></span>
                      <button type="button" class="open" (click)="open(t)">
                        @if (t.key) {
                          <span class="mut small num">{{ t.key }}&nbsp;</span>
                        }
                        <span class="title">{{ t.title }}</span>
                        @if (t.projectName) {
                          <span class="mut small"><br />{{ t.projectName }}{{ t.status ? ' · ' + t.status : '' }}</span>
                        }
                        @if (meta(t); as m) {
                          <span class="small"><br />{{ m }}</span>
                        }
                      </button>
                      <span class="tools">
                        <button appButton="icon" type="button" [class.pin]="t.pinned" [attr.aria-pressed]="t.pinned" [attr.aria-label]="(t.pinned ? 'Unpin ' : 'Pin ') + t.title" (click)="pin(t, !t.pinned)">
                          <app-icon name="star" [size]="16" />
                        </button>
                        <button appButton="icon" type="button" [attr.aria-label]="'Actions for ' + t.title" [cdkMenuTriggerFor]="menu"><app-icon name="dots" [size]="16" /></button>
                      </span>
                      <ng-template #menu>
                        <div cdkMenu class="menu">
                          <div class="menu-head"><b>Move to</b></div>
                          @for (x of buckets; track x.id) {
                            @if (x.id !== t.bucket) {
                              <button cdkMenuItem class="menu-item" type="button" (click)="move(t, x.id)">{{ x.title }}</button>
                            }
                          }
                          <button cdkMenuItem class="menu-item" type="button" (click)="done(t)">{{ doneLabel(t) }}</button>
                          @if (t.kind === 'Todo') {
                            <button cdkMenuItem class="menu-item" type="button" (click)="open(t)">Edit</button>
                            <button cdkMenuItem class="menu-item" type="button" (click)="remove(t)">Delete</button>
                          }
                        </div>
                      </ng-template>
                    </div>
                    <div class="acts">
                      <button type="button" class="done" (click)="done(t)">{{ doneLabel(t) }}</button>
                      <button type="button" class="move" (click)="move(t, next(t.bucket))">{{ nextLabel(t.bucket) }}</button>
                    </div>
                  </div>
                } @empty {
                  <div class="mut small empty">{{ b.empty }}</div>
                }
              </div>
            </section>
          }
        </div>
      }
    } @else {
      <div class="mut">Loading…</div>
    }
  `,
})
export class MyDay {
  /** My Day and Pulse API client. */
  private readonly api = inject(WorkApi);
  /** Tickets API client (Done on tickets and reviews). */
  private readonly tickets = inject(TicketsApi);
  /** Signed-in user. */
  private readonly auth = inject(AuthService);
  /** Opens dialogs and side panels. */
  private readonly overlays = inject(Overlays);
  /** Shows toast messages. */
  private readonly toasts = inject(Toasts);
  /** Page load time, for the date line. */
  protected readonly now = new Date();
  /** Loaded My Day; null while loading. */
  protected readonly day = signal<Day | null>(null);
  /** Error text to show; null when none. */
  protected readonly error = signal<string | null>(null);
  /** Buckets in order. */
  protected readonly buckets = BUCKETS;
  /** Badge per kind. */
  protected readonly tags = TAGS;
  /** Row meta line. */
  protected readonly meta = (t: DayItem) => itemMeta(t);
  /** Phones swipe instead of dragging. */
  protected readonly narrow = typeof matchMedia !== 'undefined' && matchMedia('(max-width: 640px)').matches;
  /** Every item, ranked by the server. */
  protected readonly items = computed(() => this.day()?.items ?? []);

  /** Standup API. */
  private readonly standup = inject(StandupApi);
  /** True once today's standup is posted. */
  protected readonly posted = signal(true);
  /** When the end-of-day prompt shows ("HH:mm:ss"); null = never. */
  private readonly standupAt = signal<string | null>(null);
  /** Shows the end-of-day prompt: past the user's standup time and not posted yet. */
  protected readonly standupDue = computed(() => {
    const at = this.standupAt();
    const d = new Date();
    const now = `${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}`;
    return !this.posted() && !!at && now >= at.slice(0, 5);
  });

  /** Loads My Day (again after a new ticket) and the standup state. */
  constructor() {
    effect(() => {
      this.tickets.created();
      untracked(() => void this.load());
    });
    const notes = inject(NotificationsService);
    void Promise.all([this.standup.draft(), notes.prefs()]).then(
      ([d, p]) => {
        this.posted.set(!!d.posted);
        this.standupAt.set(p.standupAt);
      },
      () => undefined,
    );
  }

  /** Opens the standup dialog. */
  protected writeUpdate(): void {
    this.overlays.openDialog<boolean, null, StandupDialog>(StandupDialog, null, 'Today’s update').closed.subscribe((ok) => {
      if (ok) this.posted.set(true);
    });
  }

  /**
   * Items in one bucket, in ranked order.
   * @param b The bucket.
   */
  protected inBucket(b: Bucket): DayItem[] {
    return this.items().filter((i) => i.bucket === b);
  }

  /**
   * The bucket after this one (swipe "Move").
   * @param b The bucket.
   */
  protected next(b: Bucket): Bucket {
    return b === 'Today' ? 'ThisWeek' : b === 'ThisWeek' ? 'Later' : 'Today';
  }

  /**
   * Swipe "Move" label.
   * @param b The current bucket.
   */
  protected nextLabel(b: Bucket): string {
    return BUCKETS.find((x) => x.id === this.next(b))!.title;
  }

  /**
   * What "Done" means for this kind.
   * @param t The item.
   */
  protected doneLabel(t: DayItem): string {
    return t.kind === 'Mention' ? 'Mark read' : t.kind === 'Review' ? 'Reviewed' : t.kind === 'Qa' ? 'Open to test' : 'Done';
  }

  /**
   * Drop: into another bucket moves it there; inside a bucket, a pinned item takes its new place among the pins.
   * @param e The drop event.
   */
  protected async drop(e: CdkDragDrop<Bucket, Bucket, DayItem>): Promise<void> {
    const t = e.item.data;
    if (e.container !== e.previousContainer) return this.move(t, e.container.data);
    if (!t.pinned || e.previousIndex === e.currentIndex) return;
    const pins = this.inBucket(t.bucket).filter((i) => i.pinned && i.id !== t.id);
    const i = Math.min(e.currentIndex, pins.length);
    const [before, after] = [pins[i - 1], pins[i]].map((p, k) => p?.order ?? (p ? i - 1 + k : undefined));
    const order = before === undefined ? (after ?? 1) - 1 : after === undefined ? before + 1 : (before + after) / 2;
    await this.save(t, { order });
  }

  /**
   * Moves an item to a bucket (this week only).
   * @param t The item.
   * @param bucket The bucket.
   */
  protected move(t: DayItem, bucket: Bucket): Promise<void> {
    return this.save(t, { bucket });
  }

  /**
   * Pins (to the bottom of the pins) or unpins.
   * @param t The item.
   * @param pinned Pin it.
   */
  protected pin(t: DayItem, pinned: boolean): Promise<void> {
    const orders = this.items().filter((i) => i.pinned).map((i) => i.order ?? 0);
    return this.save(t, pinned ? { pinned, order: orders.length ? Math.max(...orders) + 1 : 1 } : { pinned });
  }

  /**
   * Done: to-do ticked, ticket to Done, review cleared, mention read; QA opens the ticket to test.
   * @param t The item.
   */
  protected async done(t: DayItem): Promise<void> {
    try {
      if (t.kind === 'Todo') await this.api.updateTodo(t.id, { done: true });
      else if (t.kind === 'Mention') await this.api.mentionRead(t.id);
      else if (t.kind === 'Review') await this.tickets.addWatcher(t.ticketId!, this.auth.me()!.userId, false);
      else if (t.kind === 'Qa' || !t.doneStatusId) return this.open(t);
      else await this.tickets.update(t.ticketId!, { statusId: t.doneStatusId });
      this.toasts.show(`${t.key ?? t.title}: ${this.doneLabel(t).toLowerCase()}.`);
    } catch (e) {
      this.toasts.show(problem(e).title);
    }
    await this.load();
  }

  /**
   * Edits the text of a private to-do.
   * @param t The to-do.
   */
  private async rename(t: DayItem): Promise<void> {
    const title = await ask(this.overlays, { title: 'Edit to-do', confirm: 'Save', label: 'To-do', value: t.title });
    if (title) await this.change(this.api.updateTodo(t.id, { title: String(title) }));
  }

  /**
   * Deletes a private to-do.
   * @param t The to-do.
   */
  protected remove(t: DayItem): Promise<void> {
    return this.change(this.api.deleteTodo(t.id));
  }

  /**
   * Waits for a change and reloads; shows the problem if it failed.
   * @param work The request.
   */
  private async change(work: Promise<unknown>): Promise<void> {
    try {
      await work;
    } catch (e) {
      this.toasts.show(problem(e).title);
    }
    await this.load();
  }

  /**
   * Adds a private to-do.
   * @param title The title box.
   * @param due The due date box.
   */
  protected async addTodo(title: HTMLInputElement, due: HTMLInputElement): Promise<void> {
    if (!title.value.trim()) return title.focus();
    try {
      await this.api.addTodo(title.value.trim(), due.value || null);
      title.value = due.value = '';
      await this.load();
    } catch (e) {
      this.toasts.show(problem(e).title);
    }
  }

  /**
   * Opens the ticket side panel (a mention is marked read), or the text of a private to-do; reloads when it closes.
   * @param t The item.
   */
  protected open(t: DayItem): void {
    if (t.kind === 'Todo') return void this.rename(t);
    if (!t.key) return;
    if (t.kind === 'Mention') void this.api.mentionRead(t.id);
    this.overlays.openSidePanel(TicketPanel, { key: t.key }, `Ticket ${t.key}`).closed.subscribe(() => void this.load());
  }

  /**
   * Saves a plan change, shows it at once, then reloads the ranked list.
   * @param t The item.
   * @param plan The change.
   */
  private async save(t: DayItem, plan: { pinned?: boolean; order?: number; bucket?: Bucket }): Promise<void> {
    this.day.update((d) => (d ? { ...d, items: d.items.map((i) => (i.id === t.id ? { ...i, ...plan } : i)) } : d));
    try {
      await this.api.plan(t.id, plan);
    } catch (e) {
      this.toasts.show(problem(e).title);
    }
    await this.load();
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
