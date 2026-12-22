import { DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';
import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { DomSanitizer, SafeResourceUrl } from '@angular/platform-browser';
import { Button } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { Overlays } from '../../shared/ui/overlays';
import { DriveApi, DriveFile } from './drive.api';

export interface PreviewData {
  projectId: string;
  file: DriveFile;
}

/**
 * Opens a file the way FR-17.7 asks: images in a lightbox and PDFs inline (the browser's own viewer, no PDF.js) on
 * wide screens; phones and other types follow the link (new tab or download).
 * @returns True when the dialog opened (the caller then cancels the link's default).
 */
export function openPreview(overlays: Overlays, projectId: string, file: DriveFile): boolean {
  if (!file.preview || matchMedia('(max-width: 767px)').matches) return false;
  overlays.openDialog(FilePreview, { projectId, file } satisfies PreviewData, `Preview of ${file.name}`, true);
  return true;
}

/** Lightbox for an image, inline frame for a PDF. */
@Component({
  selector: 'app-file-preview',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Button, Icon],
  styles: `
    :host { display: grid; gap: 10px; }
    h2 { margin: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    img { max-width: 100%; max-height: 78vh; margin: auto; border-radius: 10px; background: var(--track); }
    iframe { width: 100%; height: 78vh; border: 1px solid var(--line); border-radius: 10px; background: var(--field); }
  `,
  template: `
    <div class="row-wrap">
      <h2 class="grow">{{ data.file.name }}</h2>
      <a appButton="icon" class="flat" [href]="url(true)" [attr.aria-label]="'Download ' + data.file.name"><app-icon name="download" [size]="16" /></a>
      <button appButton="icon" type="button" aria-label="Close preview" (click)="ref.close()"><app-icon name="close" /></button>
    </div>
    @if (data.file.image) {
      <img [src]="url()" [alt]="data.file.name" />
    } @else {
      <iframe [src]="frame" [title]="data.file.name"></iframe>
    }
  `,
})
export class FilePreview {
  protected readonly ref = inject(DialogRef);
  protected readonly data = inject<PreviewData>(DIALOG_DATA);
  private readonly api = inject(DriveApi);
  /** Same-origin content URL (redirects to the storage host, allowed by CSP frame-src). */
  protected readonly frame: SafeResourceUrl = inject(DomSanitizer).bypassSecurityTrustResourceUrl(this.url());

  /**
   * Content link.
   * @param download True to save.
   */
  protected url(download = false): string {
    return this.api.contentUrl(this.data.projectId, this.data.file.id, download);
  }
}
