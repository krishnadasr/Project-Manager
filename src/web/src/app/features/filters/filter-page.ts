import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { problem } from '../../core/api/api';
import { ask } from '../../shared/ui/ask-dialog';
import { Avatar, Badge } from '../../shared/ui/avatar-badge';
import { Button } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { Option } from '../../shared/ui/multi-select';
import { Overlays } from '../../shared/ui/overlays';
import { Toasts } from '../../shared/ui/toast';
import { LAST_PROJECT_KEY } from '../board/project-board';
import { TicketFilter, filterQuery, parseFilter } from '../board/ticket-filter';
import { ProjectsApi } from '../projects/projects.api';
import { TicketPanel } from '../tickets/ticket-panel';
import { typeLabel } from '../tickets/tickets.api';
import { FilterSentence } from './filter-sentence';
import { CATEGORY_WORDS, FilterOptions, FilterResult, FilterView, FiltersApi, filterLink } from './filters.api';
import { ShareData, ShareDialog } from './share-dialog';

/** One filter: its sentence, its tickets, and who can see it. /filters/new starts an empty one. */
@Component({
  selector: 'app-filter-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, RouterLink, Avatar, Badge, Button, FilterSentence, Icon],
  styles: `
    .say { overflow: visible; margin-bottom: 18px; padding: 18px 22px; }
    .say::after { border-radius: inherit; }
    .bar { display: flex; flex-wrap: wrap; align-items: center; gap: 10px; }
    .count { display: flex; align-items: baseline; gap: 8px; }
    .count b { font-size: 34px; line-height: 1; letter-spacing: -0.03em; }
    .mix { flex: 1 1 260px; }
    .strip { display: flex; gap: 3px; height: 8px; }
    .strip span { min-width: 8px; border-radius: 4px; background: var(--c); transition: flex-grow .35s cubic-bezier(.2, .8, .2, 1); }
    .keys { display: flex; flex-wrap: wrap; gap: 4px 14px; margin-top: 6px; }
    .keys span { display: inline-flex; align-items: center; gap: 6px; }
    .dot { background: var(--c); }
    .ToDo { --c: color-mix(in srgb, var(--mut) 55%, transparent); }
    .InProgress { --c: var(--chart-1); }
    .Done { --c: var(--ok); }
    .result { margin: 14px 0 12px; display: flex; flex-wrap: wrap; align-items: center; gap: 12px 28px; }
    .title-btn { all: unset; cursor: pointer; font-weight: 600; color: var(--ink); overflow-wrap: anywhere; }
    .title-btn:focus-visible { outline: 2px solid var(--pri); outline-offset: 2px; border-radius: 4px; }
    .tags { display: inline-flex; flex-wrap: wrap; gap: 4px; margin-left: 8px; }
    .tags app-badge { font-weight: 500; font-size: 11px; }
    .who { display: inline-flex; align-items: center; gap: 6px; }
    .busy { opacity: .55; transition: opacity .2s .15s; }
    @media (prefers-reduced-motion: reduce) { .strip span, .busy { transition: none; } }
    @media (max-width: 767px) { .page-head h1 { flex-basis: 100%; } .say { padding: 14px 16px; } .tags { margin-left: 0; } }
  `,
  template: `
    <div class="mut small"><a routerLink="/app/filters">Filters</a> / {{ missing() ? 'Not available' : (view()?.name ?? 'New filter') }}</div>
    @if (missing()) {
      <section class="box stack" style="padding:24px;max-width:560px;margin-top:14px">
        <h1>This filter isn’t available</h1>
        <div class="mut">It may have been deleted, or it isn’t shared with you. Ask the person who sent the link to add you, and check that you can open its project.</div>
        <a appButton style="align-self:start" routerLink="/app/filters">See your filters</a>
      </section>
    } @else {
      <div class="page-head">
        <h1>{{ view()?.name ?? 'New filter' }}</h1>
        @if (view(); as v) {
          @if (v.mine) {
            @if (dirty()) {
              <button appButton="flat" type="button" (click)="undo()">Undo</button>
              <button appButton="primary" type="button" [disabled]="busy()" (click)="saveChanges(v)">Save changes</button>
            }
            <button appButton type="button" (click)="share(v)"><app-icon [name]="v.shared ? 'workload' : v.people?.length ? 'people' : 'lock'" [size]="16" />{{ v.shared ? 'Shared with its projects' : v.people?.length ? 'Shared with ' + v.people?.length : 'Only you' }}</button>
          } @else {
            <span class="who mut"><app-avatar [name]="v.owner" [size]="26" />From {{ v.owner }}</span>
            @if (dirty()) { <button appButton="flat" type="button" (click)="undo()">Undo</button> }
            <button appButton type="button" (click)="share()"><app-icon name="plus" [size]="16" />Save my own copy</button>
          }
          <button appButton="icon" type="button" aria-label="Copy link" title="Copy link" (click)="copy(v)"><app-icon name="link" [size]="16" /></button>
          @if (v.mine) {
            <button appButton="icon" type="button" aria-label="Delete filter" title="Delete filter" (click)="remove(v)"><app-icon name="trash" [size]="16" /></button>
          }
        } @else if (projectIds().length) {
          <button appButton="primary" type="button" (click)="share()"><app-icon name="link" [size]="16" />Save and share</button>
        }
      </div>

      @if (projectIds().length) {
        <section class="card say" aria-label="Filter">
          <app-filter-sentence [f]="f()" (fChange)="f.set($event)" [projectIds]="projectIds()" (projectIdsChange)="projectIds.set($event)" [projects]="projects()" [options]="options()" />
        </section>
      } @else if (noProjects()) {
        <div class="notice">You need a project first. <a routerLink="/app/projects">Go to Projects</a></div>
      }

      @if (error()) {
        <div class="alert" role="alert">{{ error() }}</div>
      }
      @if (result(); as r) {
        <div [class.busy]="loading()" [attr.aria-busy]="loading()">
          <div class="result">
            <div class="count" role="status"><b class="num">{{ r.total }}</b><span class="mut">{{ r.total === 1 ? 'ticket' : 'tickets' }}</span></div>
            @if (r.total) {
              <div class="mix">
                <div class="strip" aria-hidden="true">@for (m of mix(); track m.key) { <span [class]="m.key" [style.flex-grow]="m.count"></span> }</div>
                <div class="keys small mut">@for (m of mix(); track m.key) { <span [class]="m.key"><i class="dot"></i><b class="num">{{ m.count }}</b>{{ m.word }}</span> }</div>
              </div>
            }
          </div>
          @if (r.total > r.tickets.length) {
            <div class="mut small" style="margin-bottom:8px">Showing the {{ r.tickets.length }} changed last. Add a condition to narrow it down.</div>
          }
          <section class="box" style="overflow:hidden">
            <table class="table">
              <thead><tr><th>Key</th><th>Title</th><th>Status</th><th>Assignee</th><th>Priority</th><th>Due</th></tr></thead>
              <tbody>
                @for (t of r.tickets; track t.id) {
                  <tr>
                    <td class="mut num">{{ t.key }}</td>
                    <td>
                      <button type="button" class="title-btn" (click)="open(t.key)">{{ t.title }}</button>
                      <span class="tags">
                        @if (t.type === 'Bug' || t.type === 'Epic') { <app-badge [tone]="t.type === 'Bug' ? 'late' : 'watch'">{{ typeLabel(t.type) }}</app-badge> }
                        @if (t.blocked) { <app-badge tone="block">Blocked</app-badge> }
                        @for (l of t.labels; track l) { <app-badge>{{ l }}</app-badge> }
                      </span>
                    </td>
                    <td data-label="Status"><app-badge [tone]="t.category === 'Done' ? 'ok' : t.category === 'InProgress' ? 'watch' : undefined">{{ t.status ?? '—' }}</app-badge></td>
                    <td data-label="Assignee">@if (t.assignee) { <span class="who"><app-avatar [name]="t.assignee" [size]="22" />{{ t.assignee }}</span> } @else { <span class="mut">Unassigned</span> }</td>
                    <td class="mut" data-label="Priority">{{ t.priority }}</td>
                    <td class="mut num" data-label="Due">{{ t.dueDate ? (t.dueDate | date: 'd MMM y') : '—' }}</td>
                  </tr>
                } @empty {
                  <tr><td colspan="6" class="mut">Nothing matches right now. New tickets show up here as soon as they fit.</td></tr>
                }
              </tbody>
            </table>
          </section>
          @if (view() && !view()!.mine) {
            <div class="mut small" style="margin-top:10px">You see tickets from the projects you can open.</div>
          }
        </div>
      } @else if (!error() && !noProjects()) {
        <div class="mut">Loading…</div>
      }
    }
  `,
})
export class FilterPage {
  /** Filter id, or "new" (route param). */
  readonly id = input.required<string>();
  private readonly api = inject(FiltersApi);
  private readonly projectsApi = inject(ProjectsApi);
  private readonly overlays = inject(Overlays);
  private readonly toasts = inject(Toasts);
  private readonly router = inject(Router);
  protected readonly typeLabel = typeLabel;

  /** The saved filter; null for a new one. */
  protected readonly view = signal<FilterView | null>(null);
  /** The filter on screen, saved or not. */
  protected readonly f = signal<TicketFilter>(parseFilter('sprint=all'));
  protected readonly projectIds = signal<string[]>([]);
  protected readonly projects = signal<Option[]>([]);
  protected readonly options = signal<FilterOptions | null>(null);
  protected readonly result = signal<FilterResult | null>(null);
  protected readonly loading = signal(false);
  protected readonly busy = signal(false);
  protected readonly missing = signal(false);
  protected readonly noProjects = signal(false);
  protected readonly error = signal<string | null>(null);

  /** The filter as a URL query. */
  private readonly query = computed(() => filterQuery(this.f(), this.view()?.query));
  /** What a saved filter would have to differ from. */
  private readonly saved = computed(() => {
    const v = this.view();
    return v && [filterQuery(parseFilter(v.query), v.query), ...v.projects.map((p) => p.id)].join();
  });
  /** Changed and not saved. */
  protected readonly dirty = computed(() => this.saved() !== null && this.saved() !== [this.query(), ...this.projectIds()].join());
  /** Share of each status category, in board order. */
  protected readonly mix = computed(() =>
    (['ToDo', 'InProgress', 'Done'] as const).map((key) => ({ key, word: CATEGORY_WORDS[key], count: this.result()?.categories.find((c) => c.category === key)?.count ?? 0 })).filter((m) => m.count),
  );
  /** Number of the latest request; older answers are dropped. */
  private latest = 0;
  /** Query of the result on screen. */
  private shown = '';

  /** Loads the filter; then every change of the sentence loads its tickets. */
  constructor() {
    effect(() => {
      const id = this.id();
      untracked(() => void this.load(id));
    });
    effect(() => {
      const ids = this.projectIds();
      if (ids.length) void this.api.options(ids).then((o) => ids === this.projectIds() && this.options.set(o), () => undefined);
    });
    effect((onCleanup) => {
      const [ids, query] = [this.projectIds(), this.query()];
      if (!ids.length || this.shown === ids + query) return;
      const timer = setTimeout(() => void this.preview(ids, query), 250);
      onCleanup(() => clearTimeout(timer));
    });
  }

  /**
   * Loads a saved filter with its tickets, or starts a new one on the project last used.
   * @param id The route's id.
   */
  private async load(id: string): Promise<void> {
    this.missing.set(false);
    this.error.set(null);
    this.result.set(null);
    this.view.set(null);
    this.projectIds.set([]);
    const turn = ++this.latest;
    try {
      const [projects, r] = await Promise.all([this.projectsApi.list(), id === 'new' ? null : this.api.open(id)]);
      if (turn !== this.latest) return;
      const own = r?.view?.projects ?? [];
      // An archived project is not in the list, but a filter can still cover it.
      this.projects.set([...projects, ...own.filter((p) => !projects.some((x) => x.id === p.id))].map((p) => ({ value: p.id, label: p.name })));
      if (r?.view) {
        this.view.set(r.view);
        this.undo();
        this.shown = this.projectIds() + this.query();
        this.result.set(r);
      } else {
        const last = localStorage.getItem(LAST_PROJECT_KEY);
        const start = projects.find((p) => p.id === last) ?? projects[0];
        this.f.set(parseFilter('sprint=all'));
        this.noProjects.set(!start);
        if (start) this.projectIds.set([start.id]);
      }
    } catch (e) {
      const p = problem(e);
      if (p.status === 404) this.missing.set(true);
      else this.error.set(p.title);
    }
  }

  /**
   * Tickets of the sentence as it is now.
   * @param ids Projects.
   * @param query Filter.
   */
  private async preview(ids: string[], query: string): Promise<void> {
    const turn = ++this.latest;
    this.loading.set(true);
    try {
      const r = await this.api.preview(ids, query);
      if (turn !== this.latest) return;
      this.shown = ids + query;
      this.result.set(r);
      this.error.set(null);
    } catch (e) {
      if (turn === this.latest) this.error.set(problem(e).title);
    } finally {
      if (turn === this.latest) this.loading.set(false);
    }
  }

  /** Back to the filter as saved. */
  protected undo(): void {
    const v = this.view()!;
    this.f.set(parseFilter(v.query));
    this.projectIds.set(v.projects.map((p) => p.id));
  }

  /**
   * Saves the changed sentence; name and people stay.
   * @param v The filter.
   */
  protected async saveChanges(v: FilterView): Promise<void> {
    this.busy.set(true);
    try {
      await this.api.update(v.id, { name: v.name, kind: this.kind(), query: this.query(), shared: v.shared, projectIds: this.projectIds(), people: v.people ?? [] });
      this.toasts.show('Saved.');
      await this.load(v.id);
    } catch (e) {
      this.toasts.show(problem(e).title);
    } finally {
      this.busy.set(false);
    }
  }

  /**
   * Opens the dialog for name and people: for your filter, or to save a new one (also a copy of someone else's).
   * @param view Your filter.
   */
  protected share(view?: FilterView): void {
    const open = this.options()?.projects ?? [];
    const projects = this.projectIds().map((id) => ({ id, name: this.projects().find((p) => p.value === id)?.label ?? '' }));
    const data: ShareData = { view, kind: this.kind(), query: this.query(), projects, canShare: projects.every((p) => open.find((o) => o.id === p.id)?.canShare) };
    this.overlays.openDialog<string, ShareData, ShareDialog>(ShareDialog, data, view ? 'Share this filter' : 'Save this filter').closed.subscribe((id) => {
      if (id && id === this.id()) void this.load(id);
      else if (id) void this.router.navigate(['/app/filters', id]);
    });
  }

  /** Board views stay board views; a filter over several projects has no board. */
  private kind(): string {
    return this.projectIds().length > 1 ? 'filter' : (this.view()?.kind ?? 'filter');
  }

  /**
   * Copies the link.
   * @param v The filter.
   */
  protected async copy(v: FilterView): Promise<void> {
    const note = v.mine && !v.shared && !v.people?.length ? 'Link copied. Only you can open it: share the filter first to send it.' : 'Link copied.';
    this.toasts.show(await navigator.clipboard.writeText(filterLink(v.id)).then(() => note, () => 'Your browser blocked copying. Copy the address of this page.'));
  }

  /**
   * Asks, then deletes the filter.
   * @param v The filter.
   */
  protected async remove(v: FilterView): Promise<void> {
    if (!(await ask(this.overlays, { title: `Delete “${v.name}”?`, body: 'Its link stops working for everyone. No ticket changes.', confirm: 'Delete filter', danger: true }))) return;
    try {
      await this.api.remove(v.id);
      await this.router.navigateByUrl('/app/filters');
    } catch (e) {
      this.toasts.show(problem(e).title);
    }
  }

  /**
   * Opens a ticket beside the list; its changes show after closing.
   * @param key The ticket.
   */
  protected open(key: string): void {
    this.overlays.openSidePanel(TicketPanel, { key }, `Ticket ${key}`).closed.subscribe(() => void this.preview(this.projectIds(), this.query()));
  }
}
