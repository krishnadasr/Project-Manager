import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, ElementRef, inject, input, output, signal, viewChild } from '@angular/core';
import { problem } from '../../core/api/api';
import { Button } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { Toasts } from '../../shared/ui/toast';
import { Attachment, DriveApi, DriveFile, MAX_FILE_BYTES, UploadTarget, fileSize } from './drive.api';

interface Upload {
  id: number;
  name: string;
  pct: number;
  ctrl: AbortController;
}

/**
 * Error text for a failed upload (server problem, network or storage error).
 * @param e The caught error.
 */
export function uploadError(e: unknown): string {
  if (e instanceof HttpErrorResponse) {
    const detail = (e.error as { detail?: string } | null)?.detail; // quota: "Your organization has used X of Y."
    return e.status === 413 && detail ? `${problem(e).title} ${detail} Empty the trash or ask an admin to upgrade.` : problem(e).title;
  }
  return e instanceof Error ? e.message : problem(e).title;
}

/**
 * Files on a ticket or comment (FR-4, FR-6): thumbnails for images, icons for the rest, drop zone, paste,
 * Files/Camera pickers, progress and cancel. With no ticket yet (Create ticket, a comment being written) files wait
 * in a list until the parent calls {@link Attachments.uploadStaged}.
 */
@Component({
  selector: 'app-attachments',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Button, Icon],
  styles: `
    :host { display: grid; gap: 8px; }
    ul { list-style: none; margin: 0; padding: 0; display: grid; gap: 6px; }
    li { display: flex; align-items: center; gap: 10px; min-width: 0; padding: 6px 8px; border-radius: 12px; background: var(--pri-soft); }
    .thumb { width: 40px; height: 40px; flex: none; border-radius: 8px; object-fit: cover; display: grid; place-items: center; background: var(--track); color: var(--mut); }
    .name { flex: 1; min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; color: var(--link); }
    progress { flex: 1; min-width: 60px; accent-color: var(--pri); }
    .drop { display: flex; flex-wrap: wrap; align-items: center; gap: 8px; padding: 10px 12px; border: 1.5px dashed var(--line); border-radius: 12px; background: var(--pri-soft); }
    .drop.over, .drop:focus-visible { border-color: var(--pri); }
    @media (pointer: fine) { .cam { display: none; } }
  `,
  template: `
    @if (files().length || uploads().length || staged().length) {
      <ul aria-label="Attached files">
        @for (a of files(); track a.file.id) {
          <li>
            @if (a.file.image) {
              <img class="thumb" [src]="api.contentUrl(projectId(), a.file.id, false, true)" alt="" loading="lazy" />
            } @else {
              <span class="thumb"><app-icon name="file" /></span>
            }
            <a class="name" [href]="url(a.file)" target="_blank" rel="noopener">{{ a.file.name }}</a>
            <span class="mut small num">{{ size(a.file.size) }}</span>
            <a appButton="icon" class="flat" [href]="url(a.file, true)" [attr.aria-label]="'Download ' + a.file.name"><app-icon name="download" [size]="16" /></a>
            @if (canRemove()) {
              <button appButton="icon" class="flat" type="button" [attr.aria-label]="'Remove ' + a.file.name" (click)="unlink(a.file)">
                <app-icon name="close" [size]="16" />
              </button>
            }
          </li>
        }
        @for (u of uploads(); track u.id) {
          <li>
            <span class="thumb"><app-icon name="upload" /></span>
            <span class="name" style="color:inherit">{{ u.name }}</span>
            <progress max="100" [value]="u.pct" [attr.aria-label]="'Uploading ' + u.name"></progress>
            <button appButton="icon" class="flat" type="button" [attr.aria-label]="'Cancel upload of ' + u.name" (click)="u.ctrl.abort()">
              <app-icon name="close" [size]="16" />
            </button>
          </li>
        }
        @for (s of staged(); track $index) {
          <li>
            <span class="thumb"><app-icon [name]="s.type.startsWith('image/') ? 'image' : 'file'" /></span>
            <span class="name" style="color:inherit">{{ s.name }}</span>
            <span class="mut small num">{{ size(s.size) }}</span>
            <button appButton="icon" class="flat" type="button" [attr.aria-label]="'Remove ' + s.name" (click)="unstage($index)">
              <app-icon name="close" [size]="16" />
            </button>
          </li>
        }
      </ul>
    }
    @if (canAdd()) {
      <div
        class="drop"
        tabindex="0"
        role="group"
        aria-label="Attach files: drop or paste here"
        [class.over]="over()"
        (dragover)="$event.preventDefault(); over.set(true)"
        (dragleave)="over.set(false)"
        (drop)="dropped($event)"
        (paste)="pasted($event)"
      >
        <app-icon name="paperclip" [size]="16" />
        <span class="grow mut small">Drop files or paste an image · up to 25 MB</span>
        <button appButton type="button" (click)="pick.click()"><app-icon name="upload" [size]="16" />Files</button>
        <button appButton type="button" class="cam" (click)="cam.click()"><app-icon name="camera" [size]="16" />Camera</button>
        <input #pick type="file" multiple hidden (change)="chosen(pick)" />
        <input #cam type="file" accept="image/*" capture="environment" hidden (change)="chosen(cam)" />
      </div>
    }
  `,
})
export class Attachments {
  /** The project (files live in its Drive). */
  readonly projectId = input.required<string>();
  /** The ticket; null until it exists (files wait in a list). */
  readonly ticketId = input<string | null>(null);
  /** Drive mode: upload into this folder (null = top level) instead of a ticket. */
  readonly folder = input<string | null | undefined>(undefined);
  /** Comment the new files belong to. */
  readonly commentId = input<string | null>(null);
  /** Files already attached here. */
  readonly files = input<Attachment[]>([]);
  /** Show the drop zone and pickers. */
  readonly canAdd = input(false);
  /** Show remove buttons. */
  readonly canRemove = input(false);
  /** Fired after uploads finish or a file is removed. */
  readonly changed = output<void>();

  /** Drive API client. */
  protected readonly api = inject(DriveApi);
  /** Shows toast messages. */
  private readonly toasts = inject(Toasts);
  /** Uploads in progress. */
  protected readonly uploads = signal<Upload[]>([]);
  /** Files waiting for the ticket or comment to exist. */
  readonly staged = signal<File[]>([]);
  /** True while files are dragged over the drop zone. */
  protected readonly over = signal(false);
  /** Last upload id given out. */
  private seq = 0;
  /** Bytes as text, for the template. */
  protected readonly size = fileSize;

  /**
   * Same-origin link to the file (redirects to a 5-minute storage link).
   * @param f The file.
   * @param download True to save it.
   */
  protected url(f: DriveFile, download = false): string {
    return this.api.contentUrl(this.projectId(), f.id, download);
  }

  /**
   * Adds files: uploads them now when the ticket exists, else keeps them for {@link uploadStaged}.
   * @param list Files from a picker, drop or paste.
   */
  add(list: File[]): void {
    const ok = list.filter((f) => {
      if (f.size > MAX_FILE_BYTES) this.toasts.show(`${f.name} is over 25 MB.`);
      return f.size > 0 && f.size <= MAX_FILE_BYTES;
    });
    const ticketId = this.ticketId();
    if (!ok.length) return;
    const folder = this.folder();
    if (folder !== undefined) {
      void this.sendAll(ok, { folderId: folder });
      return;
    }
    if (!ticketId) {
      this.staged.update((s) => [...s, ...ok]);
      return;
    }
    void this.sendAll(ok, { ticketId, commentId: this.commentId() ?? undefined });
  }

  /**
   * Uploads the waiting files once the ticket (or comment) exists.
   * @param ticketId The new ticket.
   * @param commentId The new comment, if any.
   */
  async uploadStaged(ticketId: string, commentId?: string): Promise<void> {
    const files = this.staged();
    this.staged.set([]);
    if (files.length) await this.sendAll(files, { ticketId, commentId });
  }

  /** Opens the file picker (the Drive's Upload button). */
  openPicker(): void {
    this.picker()?.nativeElement.click();
  }

  /** The hidden file input. */
  private readonly picker = viewChild<ElementRef<HTMLInputElement>>('pick');

  /**
   * Image paste anywhere inside the parent (the ticket panel forwards its paste events here).
   * @param e The paste event.
   */
  pasted(e: ClipboardEvent): void {
    const files = Array.from(e.clipboardData?.files ?? []);
    if (!files.length || !this.canAdd()) return;
    e.preventDefault();
    e.stopPropagation();
    this.add(files.map((f) => (f.name === 'image.png' ? new File([f], `pasted-${Date.now()}.png`, { type: f.type }) : f)));
  }

  /**
   * Files dropped on the zone.
   * @param e The drop event.
   */
  protected dropped(e: DragEvent): void {
    e.preventDefault();
    this.over.set(false);
    this.add(Array.from(e.dataTransfer?.files ?? []));
  }

  /**
   * Files chosen in a picker (cleared so the same file can be picked again).
   * @param input The file input.
   */
  protected chosen(input: HTMLInputElement): void {
    this.add(Array.from(input.files ?? []));
    input.value = '';
  }

  /**
   * Drops a waiting file.
   * @param i Its index.
   */
  protected unstage(i: number): void {
    this.staged.update((s) => s.filter((_, j) => j !== i));
  }

  /**
   * Removes the file from this ticket (it stays in Assets while other tickets use it).
   * @param f The file.
   */
  protected async unlink(f: DriveFile): Promise<void> {
    const ticketId = this.ticketId();
    if (!ticketId) return;
    try {
      await this.api.unlink(this.projectId(), ticketId, f.id);
      this.toasts.show(`${f.name} removed from this ticket.`);
      this.changed.emit();
    } catch (e) {
      this.toasts.show(problem(e).title);
    }
  }

  /**
   * Uploads files side by side, then tells the parent.
   * @param files The files.
   * @param target Ticket and comment.
   */
  private async sendAll(files: File[], target: UploadTarget): Promise<void> {
    await Promise.all(files.map((f) => this.send(f, target)));
    this.changed.emit();
  }

  /**
   * One upload with a progress row and a cancel button.
   * @param file The file.
   * @param target Ticket and comment.
   */
  private async send(file: File, target: UploadTarget): Promise<void> {
    const id = ++this.seq;
    const ctrl = new AbortController();
    this.uploads.update((u) => [...u, { id, name: file.name, pct: 0, ctrl }]);
    try {
      await this.api.upload(this.projectId(), file, target, (pct) => this.uploads.update((l) => l.map((x) => (x.id === id ? { ...x, pct } : x))), ctrl.signal);
    } catch (e) {
      if (!(e instanceof DOMException && e.name === 'AbortError')) this.toasts.show(`${file.name}: ${uploadError(e)}`);
    } finally {
      this.uploads.update((l) => l.filter((x) => x.id !== id));
    }
  }
}
