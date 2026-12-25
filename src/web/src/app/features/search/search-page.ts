import { ChangeDetectionStrategy, Component, computed, inject, input, resource } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { rxResource } from '@angular/core/rxjs-interop';
import { of } from 'rxjs';
import { Button, Field } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { ProjectsApi } from '../projects/projects.api';
import { HitKind, KIND_LABEL, SearchApi, SearchHit, hitUrl, remember } from './search.api';

const KINDS = Object.keys(KIND_LABEL) as HitKind[];

/** Canvas Search (FR-11.1, 11.3, 17.10): results by type with counts, filters by type, project and date, "Include archived". State lives in the URL. */
@Component({
  selector: 'app-search-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, Button, Field, Icon],
  styles: `
    .filters { display: flex; flex-wrap: wrap; gap: 8px; align-items: center; }
    .filters select, .date input { width: auto; }
    .filters .q { flex: 1 1 260px; display: flex; align-items: center; gap: 6px; padding: 0 10px; border: 1px solid var(--line); border-radius: var(--radius-pill); background: var(--field); color: var(--mut); }
    .filters .q input { border: 0; background: transparent; box-shadow: none; padding: 0; }
    .hit { display: flex; flex-direction: column; gap: 2px; padding: 10px 0; border-bottom: 1px solid var(--line); min-height: 44px; }
    .hit:last-child { border-bottom: 0; }
    .tbl { overflow-x: auto; }
    .date { display: flex; align-items: center; gap: 6px; }
    .check { display: flex; align-items: center; gap: 6px; min-height: 44px; }
  `,
  template: `
    <div class="page-head"><h1>Search</h1></div>
    <form class="filters" role="search" (submit)="$event.preventDefault(); go({ q: box.value })">
      <label class="q"><app-icon name="search" [size]="16" /><span class="sr-only">Search</span>
        <input #box appField type="search" placeholder="Search tickets, projects, people, comments, files" [value]="q() ?? ''" />
      </label>
      <select appField aria-label="Project" [value]="project() ?? ''" (change)="go({ project: $any($event.target).value || null })">
        <option value="">All projects</option>
        @for (p of projects.value() ?? []; track p.id) { <option [value]="p.id" [selected]="p.id === project()">{{ p.name }}</option> }
      </select>
      <label class="date"><span class="mut small">From</span><input appField type="date" [value]="from() ?? ''" (change)="go({ from: $any($event.target).value || null })" /></label>
      <label class="date"><span class="mut small">To</span><input appField type="date" [value]="to() ?? ''" (change)="go({ to: $any($event.target).value || null })" /></label>
      <label class="check"><input type="checkbox" [checked]="archived() === '1'" (change)="go({ archived: $any($event.target).checked ? '1' : null })" />Include archived</label>
      <button appButton="primary" type="submit">Search</button>
    </form>

    @if (q()) {
      <div class="seg glass" role="tablist" aria-label="Result type" style="margin:14px 0">
        <button type="button" role="tab" [attr.aria-selected]="!type()" (click)="go({ type: null })">All <b class="num">{{ total() }}</b></button>
        @for (k of kinds; track k) {
          <button type="button" role="tab" [attr.aria-selected]="type() === k" (click)="go({ type: k })">{{ label[k] }} <b class="num">{{ count(k) }}</b></button>
        }
      </div>
      <h2 class="sr-only" aria-live="polite">{{ result.isLoading() ? 'Searching' : total() + ' results for ' + q() }}</h2>
      @for (g of shown(); track g.kind) {
        <section class="box stack" style="padding:14px 16px;margin-bottom:12px" [attr.aria-label]="label[g.kind]">
          <h2>{{ label[g.kind] }}</h2>
          @if (g.kind === 'ticket') {
            <div class="tbl"><table class="table">
              <thead><tr><th>Key</th><th>Title</th><th>Updated</th></tr></thead>
              <tbody>
                @for (h of g.hits; track h.id) {
                  <tr><td class="mut num">{{ h.detail }}</td><td><a [routerLink]="url(h)" (click)="opened(h)">{{ h.title }}</a></td><td class="mut small">{{ day(h.at) }}</td></tr>
                }
              </tbody>
            </table></div>
          } @else {
            @for (h of g.hits; track h.id) {
              <div class="hit">
                @if (url(h); as u) { <a [routerLink]="u" (click)="opened(h)">{{ h.title }}</a> } @else { <b>{{ h.title }}</b> }
                @if (h.detail) { <span class="mut small">{{ h.detail }}</span> }
              </div>
            }
          }
        </section>
      } @empty {
        @if (!result.isLoading()) { <div class="box mut" style="padding:20px">No results you can open for “{{ q() }}”.</div> }
      }
    } @else {
      <div class="box mut" style="padding:20px;margin-top:14px">Type a ticket key, title, project, person, comment or file name. Ctrl K opens a quick version anywhere.</div>
    }
  `,
})
export class SearchPage {
  readonly q = input<string>();
  readonly type = input<HitKind>();
  readonly project = input<string>();
  readonly from = input<string>();
  readonly to = input<string>();
  readonly archived = input<string>();

  private readonly api = inject(SearchApi);
  private readonly router = inject(Router);
  private readonly projectsApi = inject(ProjectsApi);
  protected readonly kinds = KINDS;
  protected readonly label = KIND_LABEL;
  protected readonly url = hitUrl;

  protected readonly projects = resource({ loader: () => this.projectsApi.list() });

  /** Every kind, so the tabs can show counts; the type tab filters on the client. */
  protected readonly result = rxResource({
    params: () => ({ q: this.q()?.trim() ?? '', project: this.project(), from: this.from(), to: this.to(), archived: this.archived() === '1' }),
    // A new query unsubscribes the old request (cancelled, never shown late).
    stream: ({ params: p }) => {
      if (!p.q) return of(null);
      const end = p.to ? new Date(Date.parse(p.to) + 86_400_000).toISOString() : undefined; // "to" includes that whole day
      return this.api.search(p.q, { projectId: p.project, from: p.from ? new Date(p.from).toISOString() : undefined, to: end, archived: p.archived, limit: 50 });
    },
  });

  protected readonly groups = computed(() => this.result.value()?.groups ?? []);
  protected readonly shown = computed(() => this.groups().filter((g) => !this.type() || g.kind === this.type()));
  protected readonly total = computed(() => this.groups().reduce((n, g) => n + g.hits.length, 0));

  /**
   * Hits of one kind.
   * @param k The kind.
   */
  protected count(k: HitKind): number {
    return this.groups().find((g) => g.kind === k)?.hits.length ?? 0;
  }

  /**
   * Updates the URL (the page reads its state from it).
   * @param change Query params to set; null removes one.
   */
  protected go(change: Record<string, string | null>): void {
    void this.router.navigate([], { queryParams: change, queryParamsHandling: 'merge', replaceUrl: !('q' in change) });
  }

  /**
   * Keeps an opened result in Recent.
   * @param h The hit.
   */
  protected opened(h: SearchHit): void {
    const u = hitUrl(h);
    if (u) remember({ title: h.title, detail: h.detail, url: u });
  }

  /**
   * "22 Dec" from an instant.
   * @param at ISO instant.
   */
  protected day(at: string | null): string {
    return at ? new Date(at).toLocaleDateString('en-GB', { day: 'numeric', month: 'short' }) : '';
  }
}
