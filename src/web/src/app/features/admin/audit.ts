import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, DOCUMENT, inject, signal } from '@angular/core';
import { problem } from '../../core/api/api';
import { Button, Field } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { AdminApi, AuditFilter, AuditPage, saveFile } from './admin.api';

/** Admin console > Audit log: search, filter, CSV (canvas AuditLog, FR-12.4). */
@Component({
  selector: 'app-audit',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, Button, Field, Icon],
  styles: `
    .filters { display: flex; flex-wrap: wrap; gap: 10px; align-items: end; margin-bottom: 14px; }
    .filters .label { flex: 1 1 140px; }
    .filters .label:first-child { flex: 2 1 220px; }
    td { vertical-align: top; }
  `,
  template: `
    <div class="page-head">
      <h1 class="grow">Audit log</h1>
      <button appButton type="button" [disabled]="busy()" (click)="csv()"><app-icon name="download" [size]="16" />Export CSV</button>
    </div>
    <form class="filters" (submit)="$event.preventDefault()">
      <label class="label">Search <input appField type="search" placeholder="Person, target or IP address" (input)="typed($any($event.target).value)" /></label>
      <label class="label"
        >Action
        <select appField (change)="set({ action: $any($event.target).value })">
          <option value="">All actions</option>
          @for (a of data()?.actions; track a) {
            <option [value]="a" [selected]="a === filter().action">{{ a }}</option>
          }
        </select>
      </label>
      <label class="label">From <input appField type="date" (change)="set({ from: $any($event.target).value })" /></label>
      <label class="label">To <input appField type="date" (change)="set({ to: $any($event.target).value })" /></label>
    </form>
    @if (error()) {
      <div class="alert" role="alert">{{ error() }}</div>
    }
    @if (data(); as d) {
      <section class="box" style="overflow-x:auto">
        <table class="table">
          <thead><tr><th>Time</th><th>Who</th><th>Action</th><th>Target</th><th>From</th></tr></thead>
          <tbody>
            @for (e of d.entries; track e.id) {
              <tr>
                <td class="num">{{ e.at | date: 'd MMM y, HH:mm' }}</td>
                <td data-label="Who">{{ e.who }}</td>
                <td data-label="Action" class="nowrap">{{ e.action }}</td>
                <td data-label="Target"><span>{{ e.target ?? '—' }}@if (e.detail) {<div class="mut small">{{ e.detail }}</div>}</span></td>
                <td data-label="From" class="mut small num" [title]="e.userAgent ?? ''">{{ e.ip ?? '—' }}</td>
              </tr>
            } @empty {
              <tr><td colspan="5" class="mut">Nothing matches these filters.</td></tr>
            }
          </tbody>
        </table>
      </section>
      <div class="row-wrap" style="margin-top:12px">
        <span class="mut small grow">Entries can’t be changed or deleted. They are kept for 12 months.</span>
        @if (page()) {
          <button appButton type="button" (click)="go(page() - 1)">Newer</button>
        }
        @if (d.more) {
          <button appButton type="button" (click)="go(page() + 1)">Older</button>
        }
      </div>
    } @else if (!error()) {
      <div class="mut">Loading…</div>
    }
  `,
})
export class Audit {
  /** Admin API client. */
  private readonly api = inject(AdminApi);
  /** Document (download link). */
  private readonly doc = inject(DOCUMENT);
  /** Search text, action and dates; empty ones left out. */
  protected readonly filter = signal<AuditFilter>({});
  /** Page number from 0. */
  protected readonly page = signal(0);
  /** The page shown; null while loading. */
  protected readonly data = signal<AuditPage | null>(null);
  /** True while the CSV is made. */
  protected readonly busy = signal(false);
  /** Error text to show; null when none. */
  protected readonly error = signal<string | null>(null);

  /** Waits for a pause in typing. */
  private timer?: ReturnType<typeof setTimeout>;

  /** Reads the newest entries. */
  constructor() {
    void this.go(0);
  }

  /**
   * Searches 250 ms after the last key.
   * @param q The search text.
   */
  protected typed(q: string): void {
    clearTimeout(this.timer);
    this.timer = setTimeout(() => this.set({ q }), 250);
  }

  /**
   * Changes a filter and starts at the newest entry.
   * @param change The changed values; '' clears one.
   */
  protected set(change: AuditFilter): void {
    this.filter.update((f) => Object.fromEntries(Object.entries({ ...f, ...change }).filter(([, v]) => v)));
    void this.go(0);
  }

  /**
   * Shows a page.
   * @param page Page number from 0.
   */
  protected async go(page: number): Promise<void> {
    try {
      const filter = this.filter();
      const d = await this.api.audit(filter, page);
      if (filter !== this.filter()) return; // A newer filter is on its way.
      this.data.set(d);
      this.page.set(page);
      this.error.set(null);
    } catch (e) {
      this.error.set(problem(e).title);
    }
  }

  /** Downloads the filtered log. */
  protected async csv(): Promise<void> {
    this.busy.set(true);
    try {
      saveFile(this.doc, await this.api.auditCsv(this.filter()), 'audit-log.csv');
    } catch (e) {
      this.error.set(problem(e).title);
    } finally {
      this.busy.set(false);
    }
  }
}
