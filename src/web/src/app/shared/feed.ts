import { DatePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, effect, inject, input, signal, untracked } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { FieldChange } from '../core/api/work';
import { TicketPanel } from '../features/tickets/ticket-panel';
import { Avatar } from './ui/avatar-badge';
import { Button } from './ui/button';
import { Overlays } from './ui/overlays';

interface FeedItem {
  id: string;
  key: string;
  title: string;
  projectName: string;
  actorName: string;
  kind: string;
  changes: FieldChange[];
  at: string;
}

/**
 * One activity line, e.g. "moved MA-1 to Done".
 * @param a The activity entry.
 */
export function describeActivity(a: { key: string; kind: string; changes: FieldChange[] }): string {
  if (a.kind === 'Created') return `created ${a.key}`;
  const c = a.changes[0];
  if (!c) return `changed ${a.key}`;
  if (c.field === 'Status') return `moved ${a.key} to ${c.to}`;
  if (c.field === 'Blocked') return c.to ? `marked ${a.key} blocked` : `unblocked ${a.key}`;
  if (c.field === 'QA') return `QA on ${a.key}: ${c.to}`;
  return `changed ${c.field.toLowerCase()} on ${a.key}`;
}

/** Activity feed of a project or a person (FR-7.5), newest first, a page at a time. The server returns only projects the reader can open. */
@Component({
  selector: 'app-feed',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Avatar, Button, DatePipe],
  styles: `
    ul { list-style: none; margin: 0 -10px; padding: 0; }
    .row { all: unset; box-sizing: border-box; width: 100%; display: flex; align-items: center; gap: 10px; min-height: 44px; padding: 6px 10px; border-radius: 12px; cursor: pointer; }
    .row:hover { background: var(--pri-soft); }
    .row:focus-visible { outline: 2px solid var(--pri); outline-offset: -2px; }
    .t { flex-grow: 1; min-width: 0; overflow-wrap: anywhere; }
  `,
  template: `
    <ul>
      @for (a of items(); track a.id) {
        <li>
          <button type="button" class="row" (click)="open(a.key)">
            <app-avatar [name]="a.actorName" [size]="28" aria-hidden="true" />
            <span class="t"><b>{{ a.actorName }}</b> {{ describe(a) }} <span class="mut">{{ a.title }}{{ source().startsWith('/api/people') ? ' · ' + a.projectName : '' }}</span></span>
            <span class="mut small num" style="white-space:nowrap">{{ a.at | date: 'd MMM, HH:mm' }}</span>
          </button>
        </li>
      }
    </ul>
    @if (failed()) {
      <div class="alert" role="alert">The activity could not be loaded. <button appButton="flat" type="button" (click)="load()">Try again</button></div>
    } @else if (busy() && !items().length) {
      <div class="mut small">Loading…</div>
    } @else if (!items().length) {
      <div class="mut small">Nothing yet in projects you can see.</div>
    } @else if (next()) {
      <button appButton type="button" [disabled]="busy()" (click)="load()">Show older</button>
    }
  `,
})
export class Feed {
  /** Feed address: /api/projects/{id}/feed or /api/people/{id}/feed. */
  readonly source = input.required<string>();
  private readonly http = inject(HttpClient);
  private readonly overlays = inject(Overlays);
  protected readonly describe = describeActivity;
  protected readonly items = signal<FeedItem[]>([]);
  /** Where the next page starts; null = no more. */
  protected readonly next = signal<string | null>(null);
  protected readonly busy = signal(false);
  protected readonly failed = signal(false);

  /** Starts over when the address changes. */
  constructor() {
    effect(() => {
      this.source();
      untracked(() => {
        this.items.set([]);
        this.next.set(null);
        void this.load();
      });
    });
  }

  /** Loads the next page. */
  protected async load(): Promise<void> {
    const source = this.source();
    this.busy.set(true);
    try {
      const page = await firstValueFrom(this.http.get<{ items: FeedItem[]; next: string | null }>(source, { params: this.next() ? { before: this.next()! } : {} }));
      if (source !== this.source()) return;
      this.items.update((list) => [...list, ...page.items]);
      this.next.set(page.next);
      this.failed.set(false);
    } catch {
      this.failed.set(true);
    } finally {
      this.busy.set(false);
    }
  }

  /**
   * Opens a ticket in the side panel.
   * @param key Ticket key.
   */
  protected open(key: string): void {
    this.overlays.openSidePanel(TicketPanel, { key }, `Ticket ${key}`);
  }
}
