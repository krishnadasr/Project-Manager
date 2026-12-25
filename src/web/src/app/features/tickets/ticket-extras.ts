import { CdkDrag, CdkDragDrop, CdkDragHandle, CdkDropList } from '@angular/cdk/drag-drop';
import { ChangeDetectionStrategy, Component, computed, inject, input, output, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { problem } from '../../core/api/api';
import { Button, Field } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { Toasts } from '../../shared/ui/toast';
import { LINK_TYPES, LinkType, Ticket, TicketsApi, linkLabel } from './tickets.api';

/** FR-4.4 checklist inside a ticket: tick, add, delete, drag to reorder. No canvas board: follows the sub-task rows. */
@Component({
  selector: 'app-ticket-checklist',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CdkDropList, CdkDrag, CdkDragHandle, Button, Field, Icon],
  styles: `
    .item { display: flex; align-items: center; gap: 8px; padding: 6px 0; border-top: 1px solid var(--line); background: var(--card); }
    .item.done .text { text-decoration: line-through; color: var(--mut); }
    .grip { cursor: grab; color: var(--mut); display: inline-flex; }
    .bar { height: 6px; border-radius: 99px; background: var(--sub); overflow: hidden; }
    .bar > span { display: block; height: 100%; background: var(--ok); }
    h3 { font-size: 14px; margin: 6px 0; }
  `,
  template: `
    <section aria-label="Checklist">
      <h3>Checklist @if (items().length) {<span class="mut num">{{ done() }}/{{ items().length }}</span>}</h3>
      @if (items().length) {
        <div class="bar" role="progressbar" aria-label="Checklist progress" [attr.aria-valuenow]="done()" aria-valuemin="0" [attr.aria-valuemax]="items().length">
          <span [style.width.%]="(100 * done()) / items().length"></span>
        </div>
      }
      <div cdkDropList [cdkDropListDisabled]="!canEdit()" (cdkDropListDropped)="drop($event)">
        @for (i of items(); track i.id) {
          <div class="item" cdkDrag [class.done]="i.done">
            @if (canEdit()) {
              <span class="grip" cdkDragHandle aria-hidden="true"><app-icon name="menu" [size]="16" /></span>
            }
            <input type="checkbox" [checked]="i.done" [disabled]="!canEdit()" [attr.aria-label]="'Done: ' + i.text" (change)="tick(i.id, $any($event.target).checked)" />
            <span class="text grow">{{ i.text }}</span>
            @if (canEdit()) {
              <button appButton="icon" type="button" [attr.aria-label]="'Delete ' + i.text" (click)="remove(i.id)"><app-icon name="trash" [size]="16" /></button>
            }
          </div>
        }
      </div>
      @if (canEdit()) {
        <form class="row-wrap" style="margin-top:6px" (submit)="$event.preventDefault(); add(text)">
          <input appField #text class="grow" aria-label="New checklist item" maxlength="300" placeholder="Add an item" />
          <button appButton type="submit"><app-icon name="plus" [size]="16" />Add</button>
        </form>
      }
    </section>
  `,
})
export class TicketChecklist {
  /** The ticket. */
  readonly ticket = input.required<Ticket>();
  /** True when the user may edit the ticket. */
  readonly canEdit = input(false);
  /** Asks the panel to reload. */
  readonly changed = output<void>();
  /** Tickets API client. */
  private readonly api = inject(TicketsApi);
  /** Shows toast messages. */
  private readonly toasts = inject(Toasts);
  /** Items in order. */
  protected readonly items = computed(() => this.ticket().checklist ?? []);
  /** Ticked items. */
  protected readonly done = computed(() => this.items().filter((i) => i.done).length);

  /**
   * Adds an item and clears the box.
   * @param box The text box.
   */
  protected async add(box: HTMLInputElement): Promise<void> {
    if (!box.value.trim()) return box.focus();
    await this.run(this.api.addItem(this.ticket().id, box.value.trim()));
    box.value = '';
  }

  /**
   * Ticks or unticks an item.
   * @param itemId The item.
   * @param done Ticked.
   */
  protected tick(itemId: string, done: boolean): Promise<void> {
    return this.run(this.api.editItem(this.ticket().id, itemId, { done }));
  }

  /**
   * Deletes an item.
   * @param itemId The item.
   */
  protected remove(itemId: string): Promise<void> {
    return this.run(this.api.removeItem(this.ticket().id, itemId));
  }

  /**
   * Saves the new position after a drag.
   * @param e The drop event.
   */
  protected drop(e: CdkDragDrop<unknown>): Promise<void> | void {
    if (e.previousIndex === e.currentIndex) return;
    const rest = this.items().filter((_, i) => i !== e.previousIndex);
    const [before, after] = [rest[e.currentIndex - 1]?.rank, rest[e.currentIndex]?.rank];
    const rank = before === undefined ? (after ?? 1) - 1 : after === undefined ? before + 1 : (before + after) / 2;
    return this.run(this.api.editItem(this.ticket().id, this.items()[e.previousIndex].id, { rank }));
  }

  /**
   * Runs a call, then asks for a reload (or shows the error).
   * @param call The API call.
   */
  private async run(call: Promise<unknown>): Promise<void> {
    try {
      await call;
    } catch (e) {
      this.toasts.show(problem(e).title);
    }
    this.changed.emit();
  }
}

/** FR-4.3 links (relates, duplicates, blocks) and FR-4.6 watchers and reviewers. No canvas board: follows the sub-task rows. */
@Component({
  selector: 'app-ticket-links',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, Button, Field, Icon],
  styles: `
    .link { display: flex; align-items: center; gap: 8px; padding: 6px 0; border-top: 1px solid var(--line); }
    .chip { display: inline-flex; align-items: center; gap: 4px; padding: 2px 8px; border-radius: 99px; background: var(--sub); font-size: 13px; }
    h3 { font-size: 14px; margin: 6px 0; }
  `,
  template: `
    <section aria-label="Links">
      <h3>Links ({{ links().length }})</h3>
      @for (l of links(); track l.id) {
        <div class="link">
          <span class="mut small nowrap">{{ label(l.type) }}</span>
          <a class="num" [routerLink]="['/app/tickets', l.ticket.key]" (click)="navigated.emit()">{{ l.ticket.key }}</a>
          <span class="grow">{{ l.ticket.title }}</span>
          @if (canEdit()) {
            <button appButton="icon" type="button" [attr.aria-label]="'Remove link to ' + l.ticket.key" (click)="unlink(l.id)"><app-icon name="close" [size]="16" /></button>
          }
        </div>
      }
      @if (canEdit()) {
        <form class="row-wrap" style="margin-top:6px" (submit)="$event.preventDefault(); link(type.value, key)">
          <select appField #type aria-label="Link type" (change)="linkType.set($any($event.target).value)">
            @for (t of types; track t.value) {
              <option [value]="t.value">{{ t.label }}</option>
            }
          </select>
          <input appField #key aria-label="Ticket key to link" maxlength="30" placeholder="PAY-12" style="width:120px" />
          @if (linkType() === 'Duplicates') {
            <label class="check"><input type="checkbox" [checked]="closeDuplicate()" (change)="closeDuplicate.set($any($event.target).checked)" />Close this one as a duplicate</label>
          }
          <button appButton type="submit"><app-icon name="link" [size]="16" />Link</button>
        </form>
      }
    </section>
    <section aria-label="Watchers">
      <h3>Watchers ({{ watchers().length }})</h3>
      <div class="row-wrap">
        @for (w of watchers(); track w.userId) {
          <span class="chip">
            {{ w.name ?? 'Former member' }}{{ w.reviewer ? ' · reviewer' : '' }}
            @if (canEdit()) {
              <button appButton="icon" type="button" [attr.aria-label]="'Remove ' + (w.name ?? 'watcher')" (click)="unwatch(w.userId)"><app-icon name="close" [size]="14" /></button>
            }
          </span>
        } @empty {
          <span class="mut small">Nobody is watching.</span>
        }
      </div>
      @if (canEdit()) {
        <div class="row-wrap" style="margin-top:6px">
          <select appField #who aria-label="Ask someone to review">
            @for (p of ticket().people; track p.userId) {
              <option [value]="p.userId">{{ p.name }}</option>
            }
          </select>
          <button appButton type="button" (click)="ask(who.value, true)">Ask to review</button>
          <button appButton="flat" type="button" (click)="ask(who.value, false)">Add watcher</button>
        </div>
      }
    </section>
  `,
})
export class TicketLinks {
  /** The ticket. */
  readonly ticket = input.required<Ticket>();
  /** True when the user may edit the ticket. */
  readonly canEdit = input(false);
  /** Asks the panel to reload. */
  readonly changed = output<void>();
  /** A link was followed (the side panel closes). */
  readonly navigated = output<void>();
  /** Tickets API client. */
  private readonly api = inject(TicketsApi);
  /** Shows toast messages. */
  private readonly toasts = inject(Toasts);
  /** Link type options. */
  protected readonly types = LINK_TYPES;
  /** Link type → phrase. */
  protected readonly label = linkLabel;
  /** Picked link type. */
  protected readonly linkType = signal<LinkType>('Relates');
  /** Close this ticket when linking it as a duplicate. */
  protected readonly closeDuplicate = signal(true);
  /** The ticket's links. */
  protected readonly links = computed(() => this.ticket().links ?? []);
  /** Watchers and reviewers. */
  protected readonly watchers = computed(() => this.ticket().watchers ?? []);

  /**
   * Adds a link by key.
   * @param type Link type.
   * @param box The key box.
   */
  protected async link(type: string, box: HTMLInputElement): Promise<void> {
    if (!box.value.trim()) return box.focus();
    const close = type === 'Duplicates' && this.closeDuplicate();
    if (await this.run(this.api.addLink(this.ticket().id, type as LinkType, box.value.trim(), close))) {
      box.value = '';
      if (close) this.toasts.show(`${this.ticket().key} closed as a duplicate.`);
    }
  }

  /**
   * Removes a link.
   * @param linkId The link.
   */
  protected unlink(linkId: string): Promise<boolean> {
    return this.run(this.api.removeLink(this.ticket().id, linkId));
  }

  /**
   * Adds a watcher or asks them to review.
   * @param userId The member.
   * @param reviewer Ask to review.
   */
  protected ask(userId: string, reviewer: boolean): Promise<boolean> {
    return this.run(this.api.addWatcher(this.ticket().id, userId, reviewer));
  }

  /**
   * Removes a watcher.
   * @param userId The member.
   */
  protected unwatch(userId: string): Promise<boolean> {
    return this.run(this.api.removeWatcher(this.ticket().id, userId));
  }

  /**
   * Runs a call, asks for a reload, and says whether it worked.
   * @param call The API call.
   */
  private async run(call: Promise<unknown>): Promise<boolean> {
    let ok = true;
    try {
      await call;
    } catch (e) {
      ok = false;
      this.toasts.show(problem(e).title);
    }
    this.changed.emit();
    return ok;
  }
}
