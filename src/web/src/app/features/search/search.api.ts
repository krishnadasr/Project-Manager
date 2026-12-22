import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

/** What a hit is. */
export type HitKind = 'ticket' | 'project' | 'person' | 'comment' | 'file';

/** One search result (already permission-filtered by the server). */
export interface SearchHit {
  kind: HitKind;
  id: string;
  title: string;
  detail: string | null;
  projectId: string | null;
  /** Ticket key for tickets and comments, user id for people. */
  ref: string | null;
  score: number;
  at: string | null;
}

/** Results of one kind. */
export interface SearchGroup {
  kind: HitKind;
  hits: SearchHit[];
}

/** GET /api/search. */
export interface SearchResult {
  query: string;
  trigram?: boolean;
  groups: SearchGroup[];
}

/** Search filters (full Search page). */
export interface SearchOptions {
  types?: HitKind[];
  projectId?: string;
  from?: string;
  to?: string;
  archived?: boolean;
  limit?: number;
}

/** Group headings, in server order. */
export const KIND_LABEL: Record<HitKind, string> = { ticket: 'Tickets', project: 'Projects', person: 'People', comment: 'Comments', file: 'Files' };

/**
 * Where a hit opens; null = nowhere to go (people have no page yet).
 * @param h The hit.
 */
export function hitUrl(h: SearchHit): string | null {
  switch (h.kind) {
    case 'ticket':
    case 'comment':
      return `/app/tickets/${h.ref}`;
    case 'project':
      return `/app/projects/${h.id}`;
    case 'file':
      return `/app/projects/${h.projectId}/drive`;
    default:
      return null;
  }
}

/** A recently opened result, kept in this browser only. */
export interface RecentItem {
  title: string;
  detail: string | null;
  url: string;
}

const RECENT_KEY = 'pm.search.recent';

/** Recent items, newest first (palette when empty). */
export function recentItems(): RecentItem[] {
  try {
    return JSON.parse(localStorage.getItem(RECENT_KEY) ?? '[]') as RecentItem[];
  } catch {
    return [];
  }
}

/**
 * Remembers an opened item (8 at most, no duplicates).
 * @param item The item.
 */
export function remember(item: RecentItem): void {
  localStorage.setItem(RECENT_KEY, JSON.stringify([item, ...recentItems().filter((r) => r.url !== item.url)].slice(0, 8)));
}

/** FR-11 global search client. Returns an Observable so callers can cancel stale requests (switchMap). */
@Injectable({ providedIn: 'root' })
export class SearchApi {
  private readonly http = inject(HttpClient);

  /**
   * Searches everything the user may see.
   * @param q The text.
   * @param o Filters.
   */
  search(q: string, o: SearchOptions = {}): Observable<SearchResult> {
    let params = new HttpParams().set('q', q).set('limit', o.limit ?? 5);
    if (o.types?.length) params = params.set('types', o.types.join(','));
    if (o.projectId) params = params.set('projectId', o.projectId);
    if (o.from) params = params.set('from', o.from);
    if (o.to) params = params.set('to', o.to);
    if (o.archived) params = params.set('archived', true);
    return this.http.get<SearchResult>('/api/search', { params });
  }
}
