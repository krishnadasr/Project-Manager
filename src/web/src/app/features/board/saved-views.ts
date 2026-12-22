import { HttpClient } from '@angular/common/http';
import { CdkMenu, CdkMenuItem, CdkMenuTrigger } from '@angular/cdk/menu';
import { ChangeDetectionStrategy, Component, effect, inject, input, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { problem } from '../../core/api/api';
import { AskData, AskDialog } from '../../shared/ui/ask-dialog';
import { Button } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { Overlays } from '../../shared/ui/overlays';
import { Toasts } from '../../shared/ui/toast';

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
 * Saved views menu: open one (it is just the page's URL), save the current view as Private or Shared with project, delete your own.
 * Opening a view never widens access: the tickets still come from the permission-checked project endpoints.
 */
@Component({
  selector: 'app-saved-views',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CdkMenu, CdkMenuItem, CdkMenuTrigger, Button, Icon],
  styles: `.view-row { display: flex; align-items: center; } .view-row .menu-item { flex: 1; }`,
  template: `
    <button appButton type="button" [cdkMenuTriggerFor]="menu" (cdkMenuOpened)="load()"><app-icon name="star" [size]="16" />Views</button>
    <ng-template #menu>
      <div cdkMenu class="menu" style="min-width:240px">
        @for (group of [['Private', false], ['Shared with project', true]]; track group[0]) {
          @if (list().some(v => v.shared === group[1])) {
            <div class="menu-head"><b>{{ group[0] }}</b></div>
            @for (v of list(); track v.id) {
              @if (v.shared === group[1]) {
                <div class="view-row">
                  <button cdkMenuItem class="menu-item" type="button" (click)="open(v)">{{ v.name }} <span class="mut small">· {{ v.kind }}</span></button>
                  @if (v.mine) { <button cdkMenuItem appButton="icon" type="button" [attr.aria-label]="'Delete view ' + v.name" (click)="remove(v)"><app-icon name="trash" [size]="14" /></button> }
                </div>
              }
            }
          }
        }
        @if (!list().length) { <div class="menu-head mut small">No saved views yet.</div> }
        <button cdkMenuItem class="menu-item" type="button" (click)="save(false)"><app-icon name="plus" [size]="14" />Save this view (private)</button>
        @if (canShare()) { <button cdkMenuItem class="menu-item" type="button" (click)="save(true)"><app-icon name="link" [size]="14" />Save and share with project</button> }
      </div>
    </ng-template>
  `,
})
export class SavedViews {
  readonly projectId = input.required<string>();
  readonly kind = input.required<string>();
  readonly query = input('');
  readonly canShare = input(false);

  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly overlays = inject(Overlays);
  private readonly toasts = inject(Toasts);
  protected readonly list = signal<SavedView[]>([]);

  constructor() {
    effect(() => {
      this.projectId();
      this.list.set([]);
    });
  }

  /** Loads the views when the menu opens. */
  protected async load(): Promise<void> {
    try {
      this.list.set(await firstValueFrom(this.http.get<SavedView[]>(`/api/projects/${this.projectId()}/views`)));
    } catch {
      this.list.set([]);
    }
  }

  /**
   * Opens a view: its saved URL query.
   * @param v The view.
   */
  protected open(v: SavedView): void {
    void this.router.navigateByUrl(`/app/projects/${this.projectId()}${v.query ? '?' + v.query : ''}`);
  }

  /**
   * Saves the current view under a name.
   * @param shared Shared with project.
   */
  protected async save(shared: boolean): Promise<void> {
    const ask: AskData = { title: shared ? 'Save and share view' : 'Save view', body: shared ? 'Everyone in this project sees it in Views. They only ever see tickets they can open.' : 'Only you see it.', confirm: 'Save', value: '', label: 'Name' };
    const name = await firstValueFrom(this.overlays.openDialog<string | true, AskData, AskDialog>(AskDialog, ask, ask.title).closed);
    if (typeof name !== 'string') return;
    try {
      const v = await firstValueFrom(this.http.post<SavedView>(`/api/projects/${this.projectId()}/views`, { name, kind: this.kind(), query: this.query(), shared }));
      this.list.update((l) => [...l, v]);
      this.toasts.show(`Saved “${v.name}”.`);
    } catch (e) {
      this.toasts.show(problem(e).title);
    }
  }

  /**
   * Deletes one of your views.
   * @param v The view.
   */
  protected async remove(v: SavedView): Promise<void> {
    try {
      await firstValueFrom(this.http.delete(`/api/views/${v.id}`));
      this.list.update((l) => l.filter((x) => x.id !== v.id));
    } catch (e) {
      this.toasts.show(problem(e).title);
    }
  }
}
