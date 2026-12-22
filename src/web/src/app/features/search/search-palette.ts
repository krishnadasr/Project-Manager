import { DialogRef } from '@angular/cdk/dialog';
import { ChangeDetectionStrategy, Component, ElementRef, computed, inject, signal, viewChild } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import { catchError, debounceTime, distinctUntilChanged, map, of, switchMap, tap } from 'rxjs';
import { Icon } from '../../shared/ui/icon';
import { Overlays } from '../../shared/ui/overlays';
import { HitKind, KIND_LABEL, SearchApi, hitUrl, recentItems, remember } from './search.api';

/** A palette row: a hit, a recent item or a quick action. */
interface Row {
  id: string;
  group: string;
  title: string;
  detail: string | null;
  url: string | null;
  run?: () => void;
}

/**
 * Ctrl+K / Cmd+K quick search (FR-11.1, canvas Search "quick search popup"): top 5 per kind as you type (200 ms debounce, stale requests
 * cancelled), recent items and quick actions when empty, arrow keys + Enter, Escape closes.
 */
@Component({
  selector: 'app-search-palette',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Icon],
  styles: `
    :host { display: flex; flex-direction: column; max-height: min(560px, 100vh - 80px); }
    .box { display: flex; align-items: center; gap: 10px; padding: 12px 14px; border-bottom: 1px solid var(--line); }
    .box input { flex: 1; border: 0; background: transparent; font: 16px var(--font); color: var(--ink); min-height: 32px; outline: none; }
    .list { overflow-y: auto; padding: 6px; }
    .group { padding: 10px 10px 4px; font-size: 12px; font-weight: 600; color: var(--mut); }
    .row { display: flex; flex-direction: column; gap: 2px; width: 100%; text-align: left; padding: 8px 10px; min-height: 44px; border: 0; border-radius: var(--radius-field); background: transparent; color: var(--ink); font: inherit; cursor: pointer; }
    .row.on { background: var(--pri-soft); }
    .row .small { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .foot { display: flex; gap: 14px; padding: 8px 14px; border-top: 1px solid var(--line); }
    kbd { font: 11px var(--font); padding: 1px 5px; border-radius: 5px; border: 1px solid var(--line); }
    @media (max-width: 767px) { .foot { display: none; } }
  `,
  template: `
    <div class="box">
      <app-icon name="search" />
      <input #box type="search" role="combobox" aria-label="Search everything" aria-controls="palette-list" aria-autocomplete="list" autocomplete="off"
        [attr.aria-expanded]="rows().length > 0" [attr.aria-activedescendant]="rows()[active()] ? 'pal-' + active() : null"
        [placeholder]="hint()" [value]="q()" (input)="type($any($event.target).value)" (keydown)="key($event)" cdkFocusInitial />
    </div>
    <div class="list" id="palette-list" role="listbox" aria-label="Results">
      @for (r of rows(); track r.id; let i = $index) {
        @if (i === 0 || rows()[i - 1].group !== r.group) { <div class="group" role="presentation">{{ r.group }}</div> }
        <button type="button" class="row" role="option" [id]="'pal-' + i" [class.on]="i === active()" [attr.aria-selected]="i === active()" tabindex="-1"
          (mouseenter)="active.set(i)" (click)="pick(r)">
          <span>{{ r.title }}</span>
          @if (r.detail) { <span class="mut small">{{ r.detail }}</span> }
        </button>
      } @empty {
        @if (q().trim() && !loading()) { <div class="mut small" style="padding:14px" role="status">No results you can open for “{{ q().trim() }}”.</div> }
      }
    </div>
    <div class="foot mut small" aria-hidden="true"><span><kbd>↑</kbd> <kbd>↓</kbd> move</span><span><kbd>Enter</kbd> open</span><span><kbd>Esc</kbd> close</span></div>
  `,
})
export class SearchPalette {
  private readonly api = inject(SearchApi);
  private readonly router = inject(Router);
  private readonly ref = inject(DialogRef);
  private readonly overlays = inject(Overlays);

  protected readonly q = signal('');
  protected readonly active = signal(0);
  /** Only projects ("Go to project…"). */
  private readonly only = signal<HitKind | null>(null);
  protected readonly loading = signal(false);
  private readonly box = viewChild<ElementRef<HTMLInputElement>>('box');
  /** Placeholder: says what to type. */
  protected readonly hint = computed(() => (this.only() === 'project' ? 'Project name' : 'Search tickets, projects, people, comments, files'));

  /** Server results: debounced 200 ms; switchMap drops the answer of an older query. */
  private readonly result = toSignal(
    toObservable(computed(() => ({ q: this.q().trim(), only: this.only() }))).pipe(
      debounceTime(200),
      distinctUntilChanged((a, b) => a.q === b.q && a.only === b.only),
      switchMap(({ q, only }) => {
        if (!q) return of(null);
        return this.api.search(q, { types: only ? [only] : undefined }).pipe(
          map((r) => ({ q, r })),
          catchError(() => of({ q, r: { query: q, groups: [] } })),
        );
      }),
      tap(() => this.loading.set(false)),
    ),
  );

  protected readonly rows = computed<Row[]>(() => {
    const res = this.result();
    if (this.q().trim() && res) {
      const rows = res.r.groups.flatMap((g) => g.hits.map((h) => ({ id: `${h.kind}-${h.id}`, group: KIND_LABEL[h.kind], title: h.title, detail: h.detail, url: hitUrl(h) })));
      return [...rows, { id: 'all', group: 'Search', title: `See all results for “${res.q}”`, detail: null, url: `/app/search?q=${encodeURIComponent(res.q)}` }];
    }
    if (this.q().trim() || this.only()) return [];
    return [
      ...recentItems().map((r, i) => ({ id: `recent-${i}`, group: 'Recent', ...r })),
      { id: 'new', group: 'Quick actions', title: 'Create ticket', detail: null, url: null, run: () => this.createTicket() },
      { id: 'project', group: 'Quick actions', title: 'Go to project…', detail: 'Type a project name', url: null, run: () => this.only.set('project') },
    ];
  });

  constructor() {
    // A fresh result: the first row is active again.
    toObservable(this.rows).subscribe(() => this.active.set(0));
  }

  /**
   * Text typed.
   * @param v The value.
   */
  protected type(v: string): void {
    this.loading.set(true);
    this.q.set(v);
  }

  /**
   * Arrow keys move, Enter opens (Escape is the dialog's).
   * @param e The key event.
   */
  protected key(e: KeyboardEvent): void {
    const n = this.rows().length;
    if (!n) return;
    if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
      e.preventDefault();
      this.active.update((i) => (i + (e.key === 'ArrowDown' ? 1 : n - 1)) % n);
      document.getElementById(`pal-${this.active()}`)?.scrollIntoView({ block: 'nearest' });
    } else if (e.key === 'Enter') {
      e.preventDefault();
      this.pick(this.rows()[this.active()]);
    }
  }

  /**
   * Opens a row.
   * @param r The row.
   */
  protected pick(r: Row): void {
    if (r.run) {
      r.run();
      this.box()?.nativeElement.focus();
      return;
    }
    if (!r.url) return;
    if (!r.url.startsWith('/app/search')) remember({ title: r.title, detail: r.detail, url: r.url });
    this.ref.close();
    void this.router.navigateByUrl(r.url);
  }

  private createTicket(): void {
    this.ref.close();
    void import('../tickets/create-ticket').then(({ CreateTicket }) => this.overlays.openDialog(CreateTicket, {}, 'New ticket'));
  }
}
