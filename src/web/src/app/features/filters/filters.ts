import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { problem } from '../../core/api/api';
import { Button } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { Toasts } from '../../shared/ui/toast';
import { parseFilter } from '../board/ticket-filter';
import { FilterOptions, FilterView, FiltersApi, filterLink, sentence } from './filters.api';

/** Filters page: your filters and those shared with you, each one written as a sentence. */
@Component({
  selector: 'app-filters',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, Button, Icon],
  styles: `
    h2 { margin: 22px 0 10px; }
    ul { list-style: none; margin: 0; padding: 0; display: grid; grid-template-columns: repeat(auto-fill, minmax(min(300px, 100%), 1fr)); gap: 14px; }
    li.card { min-height: 164px; transition: transform .15s; }
    li.card:hover { transform: translateY(-2px); }
    .name { font-size: 16px; font-weight: 650; color: var(--ink); text-decoration: none; overflow-wrap: anywhere; }
    .name::after { content: ''; position: absolute; inset: 0; border-radius: inherit; }
    .name:focus-visible { outline: none; }
    .card:has(.name:focus-visible) { outline: 2px solid var(--pri); outline-offset: 2px; }
    .say { flex: 1; line-height: 1.65; color: var(--mut); overflow-wrap: anywhere; }
    .say b { color: var(--pri); font-weight: 600; }
    .foot { display: flex; align-items: center; gap: 8px; min-height: 30px; }
    .foot .wbtn { position: relative; z-index: 1; margin-left: auto; }
    .none { max-width: 560px; font-size: 17px; line-height: 1.7; }
    @media (prefers-reduced-motion: reduce) { li.card, li.card:hover { transition: none; transform: none; } }
  `,
  template: `
    <div class="page-head">
      <h1>Filters</h1>
      <a appButton="primary" routerLink="/app/filters/new"><app-icon name="plus" [size]="16" />New filter</a>
    </div>
    @if (error()) {
      <div class="alert" role="alert">{{ error() }}</div>
    } @else if (groups(); as groups) {
      @for (g of groups; track g.title) {
        @if (g.cards.length) {
          <h2>{{ g.title }}</h2>
          <ul>
            @for (c of g.cards; track c.view.id) {
              <li class="card">
                <a class="name" [routerLink]="['/app/filters', c.view.id]">{{ c.view.name }}</a>
                <div class="say">@for (p of c.say; track $index) {@if (p.pick) {<b>{{ p.text }}</b>} @else {{{ p.text }}}}</div>
                <div class="foot mut small">
                  <app-icon [name]="c.view.shared ? 'workload' : c.view.mine && !c.view.people?.length ? 'lock' : 'people'" [size]="15" />{{ audience(c.view) }}
                  <button type="button" class="wbtn" [attr.aria-label]="'Copy link to ' + c.view.name" title="Copy link" (click)="copy(c.view)"><app-icon name="link" [size]="16" /></button>
                </div>
              </li>
            }
          </ul>
        }
      }
      @if (!views()?.length) {
        <section class="box stack none" style="padding:24px">
          <div class="mut">Say what you want to see: “Show <b>bugs</b> in <b>Mobile app</b> assigned to <b>Sam</b> that are <b>in progress</b>”. Save it, and send the link to the people who need it.</div>
          <a appButton="primary" style="align-self:start" routerLink="/app/filters/new"><app-icon name="plus" [size]="16" />Make your first filter</a>
        </section>
      }
    } @else {
      <div class="mut">Loading…</div>
    }
  `,
})
export class Filters {
  private readonly api = inject(FiltersApi);
  private readonly toasts = inject(Toasts);
  protected readonly views = signal<FilterView[] | null>(null);
  private readonly options = signal<FilterOptions | null>(null);
  protected readonly error = signal<string | null>(null);
  /** Yours first, each with its sentence. */
  protected readonly groups = computed(() => {
    const cards = this.views()?.map((view) => ({ view, say: sentence(parseFilter(view.query), view.projects.map((p) => p.name), this.options()) }));
    return cards && [{ title: 'Yours', cards: cards.filter((c) => c.view.mine) }, { title: 'Shared with you', cards: cards.filter((c) => !c.view.mine) }];
  });

  /** Loads the filters, and the names of the people and statuses in them. */
  constructor() {
    void this.load();
  }

  private async load(): Promise<void> {
    try {
      const views = await this.api.list();
      this.options.set(views.length ? await this.api.options([...new Set(views.flatMap((v) => v.projects.map((p) => p.id)))]) : null);
      this.views.set(views);
    } catch (e) {
      this.error.set(problem(e).title);
    }
  }

  /**
   * Who can see it, in words.
   * @param v The filter.
   */
  protected audience(v: FilterView): string {
    return !v.mine ? `From ${v.owner}` : v.shared ? 'Everyone in its projects' : v.people?.length ? (v.people.length === 1 ? 'You and 1 person' : `You and ${v.people.length} people`) : 'Only you';
  }

  /**
   * Copies the link.
   * @param v The filter.
   */
  protected async copy(v: FilterView): Promise<void> {
    this.toasts.show(await navigator.clipboard.writeText(filterLink(v.id)).then(() => 'Link copied.', () => 'Your browser blocked copying. Open the filter and copy its address.'));
  }
}
