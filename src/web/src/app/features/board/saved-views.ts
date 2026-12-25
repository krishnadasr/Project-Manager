import { HttpClient } from '@angular/common/http';
import { CdkMenu, CdkMenuItem, CdkMenuTrigger } from '@angular/cdk/menu';
import { ChangeDetectionStrategy, Component, effect, inject, input, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { problem } from '../../core/api/api';
import { AuthService } from '../../core/auth/auth.service';
import { ask } from '../../shared/ui/ask-dialog';
import { Button } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { Overlays } from '../../shared/ui/overlays';
import { Toasts } from '../../shared/ui/toast';
import type { ShareData } from '../filters/share-dialog';

/** A saved view (FR-5.4). */
export interface SavedView {
  id: string;
  name: string;
  kind: string;
  /** The page's URL query: filter, view, columns, swimlanes. */
  query: string;
  shared: boolean;
  mine: boolean;
}

/**
 * Saved views menu: open one (it is just the page's URL), save the current view for yourself or for others, delete your own.
 * Opening a view never widens access: the tickets still come from the permission-checked project endpoints.
 */
@Component({
  selector: 'app-saved-views',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CdkMenu, CdkMenuItem, CdkMenuTrigger, RouterLink, Button, Icon],
  styles: `.view-row { display: flex; align-items: center; } .view-row .menu-item { flex: 1; }`,
  template: `
    <button appButton type="button" [cdkMenuTriggerFor]="menu" (cdkMenuOpened)="load()"><app-icon name="star" [size]="16" />Views</button>
    <ng-template #menu>
      <div cdkMenu class="menu" style="min-width:240px">
        @for (group of [['Yours', true], ['Shared with you', false]]; track group[0]) {
          @if (list().some(v => v.mine === group[1])) {
            <div class="menu-head"><b>{{ group[0] }}</b></div>
            @for (v of list(); track v.id) {
              @if (v.mine === group[1]) {
                <div class="view-row">
                  <button cdkMenuItem class="menu-item" type="button" (click)="open(v)">{{ v.name }} <span class="mut small">· {{ v.kind }}</span></button>
                  @if (v.mine) { <button cdkMenuItem appButton="icon" type="button" [attr.aria-label]="'Delete view ' + v.name" (click)="remove(v)"><app-icon name="trash" [size]="14" /></button> }
                </div>
              }
            }
          }
        }
        @if (!list().length) { <div class="menu-head mut small">No saved views yet.</div> }
        <button cdkMenuItem class="menu-item" type="button" (click)="save()"><app-icon name="link" [size]="14" />Save or share this view…</button>
        <a cdkMenuItem class="menu-item" routerLink="/app/filters"><app-icon name="filter" [size]="14" />All filters</a>
      </div>
    </ng-template>
  `,
})
export class SavedViews {
  readonly project = input.required<{ id: string; name: string }>();
  readonly kind = input.required<string>();
  readonly query = input('');
  readonly canShare = input(false);

  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly overlays = inject(Overlays);
  private readonly toasts = inject(Toasts);
  private readonly auth = inject(AuthService);
  protected readonly list = signal<SavedView[]>([]);

  constructor() {
    effect(() => {
      this.project();
      this.list.set([]);
    });
  }

  /** Loads the views when the menu opens. */
  protected async load(): Promise<void> {
    try {
      this.list.set(await firstValueFrom(this.http.get<SavedView[]>(`/api/projects/${this.project().id}/views`)));
    } catch {
      this.list.set([]);
    }
  }

  /**
   * Opens a view: its saved URL query on the board, or the filter page.
   * @param v The view.
   */
  protected open(v: SavedView): void {
    void this.router.navigateByUrl(v.kind === 'filter' ? `/app/filters/${v.id}` : `/app/projects/${this.project().id}${v.query ? '?' + v.query : ''}`);
  }

  /** Asks for a name and who sees it. "Me" is saved as you, so the link shows everyone the same tickets. */
  protected async save(): Promise<void> {
    const query = new URLSearchParams(this.query());
    const who = query.getAll('assignee').map((a) => (a === 'me' ? (this.auth.me()?.userId ?? a) : a));
    query.delete('assignee');
    for (const a of new Set(who)) query.append('assignee', a);
    const data: ShareData = { kind: this.kind(), query: query.toString(), projects: [this.project()], canShare: this.canShare() };
    const { ShareDialog } = await import('../filters/share-dialog');
    this.overlays.openDialog(ShareDialog, data, 'Save this filter');
  }

  /**
   * Asks, then deletes one of your views.
   * @param v The view.
   */
  protected async remove(v: SavedView): Promise<void> {
    if (!(await ask(this.overlays, { title: `Delete “${v.name}”?`, body: 'Its link stops working for everyone. No ticket changes.', confirm: 'Delete', danger: true }))) return;
    try {
      await firstValueFrom(this.http.delete(`/api/views/${v.id}`));
      this.list.update((l) => l.filter((x) => x.id !== v.id));
    } catch (e) {
      this.toasts.show(problem(e).title);
    }
  }
}
