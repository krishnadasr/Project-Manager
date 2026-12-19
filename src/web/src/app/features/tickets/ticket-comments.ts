import { DatePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, output, signal, viewChild } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { problem } from '../../core/api/api';
import { Avatar } from '../../shared/ui/avatar-badge';
import { Button, Field } from '../../shared/ui/button';
import { Toasts } from '../../shared/ui/toast';
import { Attachments } from '../drive/attachments';
import { Attachment } from '../drive/drive.api';
import { Person } from './tickets.api';

export interface TicketComment {
  id: string;
  authorUserId: string;
  authorName: string;
  body: string;
  mentions: string[];
  createdAt: string;
  editedAt: string | null;
  deleted: boolean;
  mine: boolean;
}

/**
 * Text split into plain parts and @mentions of the given people (for bold display; never HTML).
 * @param body Comment text.
 * @param people Project members.
 */
export function mentionParts(body: string, people: Person[]): { text: string; mention: boolean }[] {
  const names = people.map((p) => p.name).sort((a, b) => b.length - a.length);
  if (!names.length) return [{ text: body, mention: false }];
  const escaped = names.map((n) => n.replace(/[.*+?^${}()|[\]\\]/g, '\\$&'));
  return body
    .split(new RegExp(`(@(?:${escaped.join('|')}))`, 'g'))
    .filter(Boolean)
    .map((text) => ({ text, mention: text.startsWith('@') && names.includes(text.slice(1)) }));
}

/**
 * Ids of the people whose "@Name" is still in the text.
 * @param body Comment text.
 * @param people Project members.
 */
export function mentionedIds(body: string, people: Person[]): string[] {
  const named = new Set(mentionParts(body, people).filter((p) => p.mention).map((p) => p.text.slice(1)));
  return people.filter((p) => named.has(p.name)).map((p) => p.userId);
}

/** FR-6: comments on a ticket. Type @ to mention a project member (they get a notification and an email). */
@Component({
  selector: 'app-ticket-comments',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, Avatar, Button, Field, Attachments],
  styles: `
    .c { display: grid; grid-template-columns: 28px 1fr; gap: 8px; padding: 8px 0; border-top: 1px solid var(--line); font-size: 13px; }
    .body { white-space: pre-wrap; overflow-wrap: anywhere; margin-top: 2px; }
    .at { font-weight: 600; color: var(--link); }
    .acts { display: flex; gap: 4px; }
    .composer { display: grid; gap: 6px; margin-top: 8px; }
    .anchor { position: relative; display: grid; }
    .suggest { position: absolute; left: 0; top: 100%; z-index: 5; min-width: 220px; }
    textarea { min-height: 72px; resize: vertical; }
  `,
  template: `
    <section aria-label="Comments">
      <h3>Comments ({{ visible().length }})</h3>
      @for (c of comments(); track c.id) {
        <div class="c">
          <app-avatar [name]="c.authorName" [size]="24" />
          <div>
            <b>{{ c.authorName }}</b>
            <span class="mut small"> · {{ c.createdAt | date: 'd MMM, HH:mm' }}{{ c.editedAt ? ' · edited' : '' }}</span>
            @if (c.deleted) {
              <div class="mut small">Comment deleted.</div>
            } @else if (editing() === c.id) {
              <textarea appField aria-label="Edit comment" [value]="c.body" #edit maxlength="5000"></textarea>
              <div class="acts">
                <button appButton="primary" type="button" (click)="saveEdit(c, edit.value)">Save</button>
                <button appButton="flat" type="button" (click)="editing.set(null)">Cancel</button>
              </div>
            } @else {
              <div class="body">@for (p of parts(c.body); track $index) {@if (p.mention) {<span class="at">{{ p.text }}</span>} @else {{{ p.text }}}}</div>
              @if (filesFor(c.id).length) {
                <app-attachments
                  [projectId]="projectId()"
                  [ticketId]="ticketId()"
                  [files]="filesFor(c.id)"
                  [canRemove]="c.mine && canComment()"
                  (changed)="filesChanged.emit()"
                />
              }
              @if (c.mine && canComment()) {
                <div class="acts">
                  <button appButton="flat" type="button" (click)="editing.set(c.id)">Edit</button>
                  <button appButton="flat" type="button" (click)="remove(c)">Delete</button>
                </div>
              }
            }
          </div>
        </div>
      } @empty {
        <div class="mut small">No comments yet.</div>
      }

      @if (canComment()) {
        <div class="composer">
          <div class="anchor">
          <textarea
            appField
            aria-label="Write a comment"
            placeholder="Write a comment. Type @ to mention someone."
            maxlength="5000"
            [value]="draft()"
            (input)="typed($any($event.target))"
            (keydown)="keys($event)"
            (paste)="composerFiles()?.pasted($event)"
          ></textarea>
          @if (suggestions().length) {
            <div class="menu suggest" role="listbox" aria-label="Mention someone">
              @for (p of suggestions(); track p.userId; let i = $index) {
                <button type="button" class="menu-item" role="option" [attr.aria-selected]="i === active()" (mousedown)="$event.preventDefault(); pick(p)">
                  <app-avatar [name]="p.name" [size]="20" />{{ p.name }}
                </button>
              }
            </div>
          }
          </div>
          @if (canAttach()) {
            <app-attachments #composer [projectId]="projectId()" [canAdd]="true" />
          }
          <div><button appButton="primary" type="button" [disabled]="!draft().trim() || busy()" (click)="post()">Comment</button></div>
        </div>
      }
    </section>
  `,
})
export class TicketComments {
  /** The ticket whose comments are shown. */
  readonly ticketId = input.required<string>();
  /** Project members who can be @mentioned. */
  readonly people = input<Person[]>([]);
  /** True when the user may post. */
  readonly canComment = input(false);
  /** The ticket's project (files live in its Drive). */
  readonly projectId = input.required<string>();
  /** True when the user may attach files to a comment. */
  readonly canAttach = input(false);
  /** Every file on the ticket; each comment shows its own. */
  readonly attachments = input<Attachment[]>([]);
  /** Fired when comment files were added or removed. */
  readonly filesChanged = output<void>();
  /** Files waiting in the composer. */
  protected readonly composerFiles = viewChild<Attachments>('composer');

  /** HTTP client for API calls. */
  private readonly http = inject(HttpClient);
  /** Shows toast messages. */
  private readonly toasts = inject(Toasts);
  /** All comments, including deleted ones. */
  protected readonly comments = signal<TicketComment[]>([]);
  /** Comments that are not deleted. */
  protected readonly visible = computed(() => this.comments().filter((c) => !c.deleted));
  /**
   * Files attached to one comment.
   * @param commentId The comment.
   */
  protected filesFor(commentId: string): Attachment[] {
    return this.attachments().filter((a) => a.commentId === commentId);
  }

  /** Text in the new-comment box. */
  protected readonly draft = signal('');
  /** True while a request is running (disables buttons). */
  protected readonly busy = signal(false);
  /** Id of the comment being edited; null when none. */
  protected readonly editing = signal<string | null>(null);
  /** The text after the @ being typed, or null when not in a mention. */
  private readonly query = signal<string | null>(null);
  /** Cursor position in the draft (where @mentions go). */
  private caret = 0;
  /** Highlighted suggestion index. */
  protected readonly active = signal(0);
  /** Up to 6 members matching the typed @name. */
  protected readonly suggestions = computed(() => {
    const q = this.query();
    return q === null ? [] : this.people().filter((p) => p.name.toLowerCase().includes(q.toLowerCase())).slice(0, 6);
  });

  /** Loads the comments whenever the ticket changes. */
  constructor() {
    effect(() => void this.load(this.ticketId()));
  }

  /**
   * Comment text split into plain and @mention parts.
   * @param body Comment text.
   */
  protected parts(body: string) {
    return mentionParts(body, this.people());
  }

  /**
   * Tracks the draft and opens @mention suggestions.
   * @param el The comment box.
   */
  protected typed(el: HTMLTextAreaElement): void {
    this.draft.set(el.value);
    this.caret = el.selectionStart;
    const m = /(^|\s)@([^\s@]{0,30})$/.exec(el.value.slice(0, this.caret));
    this.query.set(m ? m[2] : null);
    this.active.set(0);
  }

  /**
   * Arrow keys, Enter/Tab and Escape for the suggestion list.
   * @param e The key event.
   */
  protected keys(e: KeyboardEvent): void {
    const list = this.suggestions();
    if (!list.length) return;
    if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
      e.preventDefault();
      this.active.update((i) => (i + (e.key === 'ArrowDown' ? 1 : list.length - 1)) % list.length);
    } else if (e.key === 'Enter' || e.key === 'Tab') {
      e.preventDefault();
      this.pick(list[this.active()]);
    } else if (e.key === 'Escape') {
      this.query.set(null);
    }
  }

  /**
   * Inserts the chosen @name.
   * @param p The person picked.
   */
  protected pick(p: Person): void {
    const text = this.draft();
    const start = text.slice(0, this.caret).lastIndexOf('@');
    this.draft.set(`${text.slice(0, start)}@${p.name} ${text.slice(this.caret)}`);
    this.query.set(null);
  }

  /** Posts the draft with its mentions. */
  protected async post(): Promise<void> {
    const body = this.draft().trim();
    this.busy.set(true);
    try {
      const posted = await firstValueFrom(
        this.http.post<TicketComment>(`/api/tickets/${this.ticketId()}/comments`, { body, mentions: mentionedIds(body, this.people()) }),
      );
      this.draft.set('');
      const composer = this.composerFiles();
      if (composer?.staged().length) {
        await composer.uploadStaged(this.ticketId(), posted.id);
        this.filesChanged.emit();
      }
      await this.load(this.ticketId()); // also picks up comments others wrote meanwhile
    } catch (e) {
      this.toasts.show(problem(e).title);
    } finally {
      this.busy.set(false);
    }
  }

  /**
   * Saves an edited comment.
   * @param c The comment.
   * @param body New text.
   */
  protected async saveEdit(c: TicketComment, body: string): Promise<void> {
    try {
      const updated = await firstValueFrom(
        this.http.patch<TicketComment>(`/api/comments/${c.id}`, { body, mentions: mentionedIds(body, this.people()) }),
      );
      this.comments.update((l) => l.map((x) => (x.id === c.id ? updated : x)));
      this.editing.set(null);
    } catch (e) {
      this.toasts.show(problem(e).title);
    }
  }

  /**
   * Deletes your comment.
   * @param c The comment.
   */
  protected async remove(c: TicketComment): Promise<void> {
    try {
      await firstValueFrom(this.http.delete(`/api/comments/${c.id}`));
      this.comments.update((l) => l.map((x) => (x.id === c.id ? { ...x, deleted: true, body: '' } : x)));
    } catch (e) {
      this.toasts.show(problem(e).title);
    }
  }

  /**
   * Loads the ticket's comments.
   * @param id The ticket id.
   */
  private async load(id: string): Promise<void> {
    try {
      this.comments.set(await firstValueFrom(this.http.get<TicketComment[]>(`/api/tickets/${id}/comments`)));
    } catch {
      this.comments.set([]);
    }
  }
}
