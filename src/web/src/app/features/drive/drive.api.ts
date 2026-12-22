import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

/** A ticket a file is used in (FR-17.4). */
export interface UsedIn {
  ticketId: string;
  /** e.g. "PRJ-1". */
  key: string;
  title: string;
  commentId: string | null;
}

export interface DriveFile {
  id: string;
  name: string;
  contentType: string;
  size: number;
  folderId: string | null;
  uploadedBy: string;
  uploadedByName: string;
  createdAt: string;
  /** Set while in the trash. */
  deletedAt: string | null;
  /** Image: show a thumbnail. */
  image: boolean;
  /** Image or PDF: opens in the browser. */
  preview: boolean;
  usedIn: UsedIn[];
}

export type FolderKind = 'Normal' | 'Dated' | 'Assets';

export interface DriveFolder {
  id: string;
  name: string;
  parentId: string | null;
  kind: FolderKind;
  createdBy: string;
  createdAt: string;
}

export interface StorageUsage {
  usedBytes: number;
  quotaBytes: number;
}

export interface Drive {
  folders: DriveFolder[];
  files: DriveFile[];
  storage: StorageUsage;
}

/** A ticket's file; commentId when it belongs to a comment. */
export interface Attachment {
  file: DriveFile;
  commentId: string | null;
}

/** Where an upload goes: a ticket (and comment) → Assets, else a Drive folder (null = top level). */
export interface UploadTarget {
  ticketId?: string;
  commentId?: string;
  folderId?: string | null;
}

/** Largest file the server accepts (Plans.MaxFileBytes). */
export const MAX_FILE_BYTES = 25 * 1024 * 1024;

/**
 * Bytes as "860 KB", "2.4 MB", "1.2 GB".
 * @param bytes Byte count.
 */
export function fileSize(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  const units = ['KB', 'MB', 'GB'];
  let v = bytes / 1024;
  let i = 0;
  while (v >= 1024 && i < units.length - 1) {
    v /= 1024;
    i++;
  }
  return `${v < 10 ? v.toFixed(1).replace(/\.0$/, '') : Math.round(v)} ${units[i]}`;
}

/**
 * Short type label for the Type column ("PDF", "Image", "Word").
 * @param name File name.
 */
export function fileKind(name: string): string {
  const ext = name.split('.').pop()?.toLowerCase() ?? '';
  if (['png', 'jpg', 'jpeg', 'gif', 'webp'].includes(ext)) return 'Image';
  if (ext === 'pdf') return 'PDF';
  if (['doc', 'docx'].includes(ext)) return 'Word';
  if (['xls', 'xlsx', 'csv'].includes(ext)) return 'Sheet';
  if (['ppt', 'pptx'].includes(ext)) return 'Slides';
  if (['zip', '7z', 'rar', 'gz'].includes(ext)) return 'Archive';
  return ext ? ext.toUpperCase() : 'File';
}

/** FR-17 Drive and attachments. Bytes go straight to blob storage with a 5-minute link; the API signs and confirms. */
@Injectable({ providedIn: 'root' })
export class DriveApi {
  /** HTTP client for API calls. */
  private readonly http = inject(HttpClient);

  /**
   * The project's folders, files (live and trash) and the org's storage use.
   * @param projectId The project.
   */
  list(projectId: string): Promise<Drive> {
    return firstValueFrom(this.http.get<Drive>(`/api/projects/${projectId}/drive`));
  }

  /**
   * A ticket's attachments, oldest first.
   * @param projectId The project.
   * @param ticketId The ticket.
   */
  attachments(projectId: string, ticketId: string): Promise<Attachment[]> {
    return firstValueFrom(this.http.get<Attachment[]>(`/api/projects/${projectId}/tickets/${ticketId}/attachments`));
  }

  /**
   * Attaches a Drive file to a ticket by link, no copy (FR-17.5). Linking again changes nothing.
   * @param projectId The project.
   * @param ticketId The ticket.
   * @param fileId The Drive file.
   */
  linkFromDrive(projectId: string, ticketId: string, fileId: string): Promise<DriveFile> {
    return firstValueFrom(this.http.post<DriveFile>(`/api/projects/${projectId}/tickets/${ticketId}/attachments/from-drive`, { fileId }));
  }

  /**
   * Removes a file from a ticket (the file stays in Assets while other tickets use it).
   * @param projectId The project.
   * @param ticketId The ticket.
   * @param fileId The file.
   */
  unlink(projectId: string, ticketId: string, fileId: string): Promise<unknown> {
    return firstValueFrom(this.http.delete(`/api/projects/${projectId}/tickets/${ticketId}/attachments/${fileId}`));
  }

  /**
   * Same-origin URL that redirects to a 5-minute link (usable as img src or a download href).
   * @param projectId The project.
   * @param fileId The file.
   * @param download True to save instead of opening.
   * @param thumb True for the small preview (the server falls back to the original).
   */
  contentUrl(projectId: string, fileId: string, download = false, thumb = false): string {
    return `/api/projects/${projectId}/drive/files/${fileId}/content${download ? '?download=true' : thumb ? '?thumb=true' : ''}`;
  }

  /**
   * Uploads one file: asks for a link (size, type and quota are checked first), PUTs the bytes to storage, confirms.
   * Aborting cancels the PUT and removes the half-made file.
   * @param projectId The project.
   * @param file The browser file.
   * @param target Ticket/comment or folder.
   * @param progress Called with 0–100.
   * @param signal Aborts the upload.
   */
  async upload(projectId: string, file: File, target: UploadTarget, progress: (pct: number) => void, signal: AbortSignal): Promise<DriveFile> {
    const base = `/api/projects/${projectId}/drive`;
    const { fileId, uploadUrl } = await firstValueFrom(
      this.http.post<{ fileId: string; uploadUrl: string }>(`${base}/uploads`, { name: file.name, size: file.size, ...target }),
    );
    try {
      await put(uploadUrl, file, progress, signal);
      return await firstValueFrom(this.http.post<DriveFile>(`${base}/files/${fileId}/confirm`, {}));
    } catch (e) {
      void firstValueFrom(this.http.delete(`${base}/files/${fileId}`)).catch(() => undefined);
      throw e;
    }
  }

  /**
   * Trash a file. Without confirm, a file used in tickets answers 409 with problem.usedIn.
   * @param projectId The project.
   * @param fileId The file.
   * @param confirm True after the "used in" warning.
   */
  remove(projectId: string, fileId: string, confirm = false): Promise<unknown> {
    return firstValueFrom(this.http.delete(`/api/projects/${projectId}/drive/files/${fileId}${confirm ? '?confirm=true' : ''}`));
  }

  /**
   * Brings a file back from the trash.
   * @param projectId The project.
   * @param fileId The file.
   */
  restore(projectId: string, fileId: string): Promise<DriveFile> {
    return firstValueFrom(this.http.post<DriveFile>(`/api/projects/${projectId}/drive/files/${fileId}/restore`, {}));
  }

  /**
   * Renames and/or moves a file.
   * @param projectId The project.
   * @param fileId The file.
   * @param body name, folderId or toRoot.
   */
  moveFile(projectId: string, fileId: string, body: { name?: string; folderId?: string; toRoot?: boolean }): Promise<DriveFile> {
    return firstValueFrom(this.http.patch<DriveFile>(`/api/projects/${projectId}/drive/files/${fileId}`, body));
  }

  /**
   * New folder; a dated one is named "{today} {name}".
   * @param projectId The project.
   * @param body name, parentId, dated.
   */
  createFolder(projectId: string, body: { name: string; parentId: string | null; dated: boolean }): Promise<DriveFolder> {
    return firstValueFrom(this.http.post<DriveFolder>(`/api/projects/${projectId}/drive/folders`, body));
  }

  /**
   * Renames and/or moves a folder.
   * @param projectId The project.
   * @param folderId The folder.
   * @param body name, folderId (new parent) or toRoot.
   */
  moveFolder(projectId: string, folderId: string, body: { name?: string; folderId?: string; toRoot?: boolean }): Promise<DriveFolder> {
    return firstValueFrom(this.http.patch<DriveFolder>(`/api/projects/${projectId}/drive/folders/${folderId}`, body));
  }

  /**
   * Deletes an empty folder.
   * @param projectId The project.
   * @param folderId The folder.
   */
  deleteFolder(projectId: string, folderId: string): Promise<unknown> {
    return firstValueFrom(this.http.delete(`/api/projects/${projectId}/drive/folders/${folderId}`));
  }

  /** The org's storage use and plan quota. */
  storage(): Promise<StorageUsage> {
    return firstValueFrom(this.http.get<StorageUsage>('/api/org/storage'));
  }
}

/**
 * PUT to a signed blob link with progress (XHR: fetch has no upload progress). No cookies or API headers go to storage.
 * @param url The create-only link.
 * @param file The bytes.
 * @param progress Called with 0–100.
 * @param signal Aborts the PUT.
 */
function put(url: string, file: File, progress: (pct: number) => void, signal: AbortSignal): Promise<void> {
  return new Promise((resolve, reject) => {
    const xhr = new XMLHttpRequest();
    xhr.open('PUT', url);
    xhr.setRequestHeader('x-ms-blob-type', 'BlockBlob');
    xhr.setRequestHeader('Content-Type', file.type || 'application/octet-stream');
    xhr.upload.onprogress = (e) => e.lengthComputable && progress(Math.round((e.loaded / e.total) * 100));
    xhr.onload = () => (xhr.status >= 200 && xhr.status < 300 ? resolve() : reject(new Error(`Upload failed (${xhr.status}).`)));
    xhr.onerror = () => reject(new Error('Upload failed. Check your connection.'));
    xhr.onabort = () => reject(new DOMException('Upload cancelled.', 'AbortError'));
    signal.addEventListener('abort', () => xhr.abort(), { once: true });
    xhr.send(file);
  });
}
