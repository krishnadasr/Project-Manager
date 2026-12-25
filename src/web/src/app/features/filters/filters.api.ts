import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { SavedView } from '../board/saved-views';
import { TicketFilter } from '../board/ticket-filter';
import { Category } from '../projects/projects.api';
import { CustomField, fieldFilters } from '../tickets/custom-fields';
import { Person, Priority, TYPES, TicketType } from '../tickets/tickets.api';

/** A saved filter (or board view) with who can see it. */
export interface FilterView {
  id: string;
  name: string;
  /** "filter", or the board view it was saved from. */
  kind: string;
  /** Filter as a URL query. */
  query: string;
  /** Everyone in its projects sees it. */
  shared: boolean;
  mine: boolean;
  owner: string;
  /** People it is shared with; only its owner gets this list. */
  people: string[] | null;
  /** Its projects that you can open. */
  projects: { id: string; key: string; name: string }[];
}

/** One ticket of a filter's result. */
export interface FilterRow {
  id: string;
  key: string;
  title: string;
  type: TicketType;
  status: string | null;
  category: Category | null;
  assignee: string | null;
  priority: Priority;
  labels: string[];
  dueDate: string | null;
  blocked: boolean;
}

export interface FilterResult {
  view: FilterView | null;
  /** All matches; `tickets` holds the first 500. */
  total: number;
  categories: { category: Category; count: number }[];
  tickets: FilterRow[];
}

/** What a filter over some projects can pick from. */
export interface FilterOptions {
  projects: { id: string; key: string; name: string; canShare: boolean }[];
  statuses: { id: string; name: string; category: Category }[];
  people: Person[];
  labels: string[];
  sprints: { id: string; name: string; status: 'Planned' | 'Active' | 'Completed' }[];
  milestones: { id: string; name: string }[];
  fields: CustomField[];
}

export interface SaveFilter {
  name: string;
  kind: string;
  query: string;
  shared: boolean;
  projectIds: string[];
  people: string[];
}

/** Status categories in the words of a sentence. */
export const CATEGORY_WORDS: Record<Category, string> = { ToDo: 'to do', InProgress: 'in progress', Done: 'done' };

/** Client of /api/views. */
@Injectable({ providedIn: 'root' })
export class FiltersApi {
  /** HTTP client for API calls. */
  private readonly http = inject(HttpClient);

  /** Every filter and view you can see. */
  list(): Promise<FilterView[]> {
    return firstValueFrom(this.http.get<FilterView[]>('/api/views'));
  }
  /**
   * A filter and its tickets; 404 when you may not see it.
   * @param id The filter.
   */
  open(id: string): Promise<FilterResult> {
    return firstValueFrom(this.http.get<FilterResult>(`/api/views/${encodeURIComponent(id)}/tickets`));
  }
  /**
   * Tickets of a filter that is not saved.
   * @param projectIds Its projects.
   * @param query The filter.
   */
  preview(projectIds: string[], query: string): Promise<FilterResult> {
    return firstValueFrom(this.http.get<FilterResult>(`/api/views/preview?${scope(projectIds)}&${query}`));
  }
  /**
   * What to pick from.
   * @param projectIds The filter's projects.
   */
  options(projectIds: string[]): Promise<FilterOptions> {
    return firstValueFrom(this.http.get<FilterOptions>(`/api/views/options?${scope(projectIds)}`));
  }
  /**
   * People who can open one of the projects.
   * @param projectIds The filter's projects.
   */
  people(projectIds: string[]): Promise<Person[]> {
    return firstValueFrom(this.http.get<Person[]>(`/api/views/people?${scope(projectIds)}`));
  }
  /**
   * Saves a new filter.
   * @param body The filter.
   */
  create(body: SaveFilter): Promise<SavedView> {
    return firstValueFrom(this.http.post<SavedView>(`/api/projects/${body.projectIds[0]}/views`, body));
  }
  /**
   * Changes your filter.
   * @param id The filter.
   * @param body All of it.
   */
  update(id: string, body: SaveFilter): Promise<unknown> {
    return firstValueFrom(this.http.put(`/api/views/${id}`, body));
  }
  /**
   * Deletes a filter.
   * @param id The filter.
   */
  remove(id: string): Promise<unknown> {
    return firstValueFrom(this.http.delete(`/api/views/${id}`));
  }
}

const scope = (projectIds: string[]) => projectIds.map((p) => 'project=' + encodeURIComponent(p)).join('&');

/**
 * The address to send to others.
 * @param id The filter.
 */
export const filterLink = (id: string): string => `${location.origin}/app/filters/${id}`;

/** Ticket types in the words of a sentence. */
export const TYPE_WORDS = TYPES.map((t) => ({ value: t.value as string, label: t.value === 'Story' ? 'stories' : t.label.toLowerCase() + 's' }));

/**
 * A filter as a sentence, for its card: text in turn with the picked words.
 * @param f The filter.
 * @param projects Names of its projects.
 * @param o Names of the ids in it.
 */
export function sentence(f: TicketFilter, projects: string[], o: FilterOptions | null): { text: string; pick: boolean }[] {
  const out: { text: string; pick: boolean }[] = [];
  const add = (text: string, ...picks: (string | undefined)[]) => {
    out.push({ text, pick: false });
    if (picks.length) out.push({ text: picks.map((p) => p ?? 'something removed').join(text.trim() === 'in' && picks === projects ? ' and ' : ' or '), pick: true });
  };
  add('Show ', ...(f.type.length ? f.type.map((t) => TYPE_WORDS.find((x) => x.value === t)?.label) : ['all tickets']));
  out.push({ text: ' in ', pick: false }, { text: projects.join(' and '), pick: true });
  if (f.assignee.length) add(' assigned to ', ...f.assignee.map((a) => (a === 'me' ? 'whoever opens it' : a === 'none' ? 'nobody' : o?.people.find((p) => p.userId === a)?.name)));
  if (f.status.length) add(' that are ', ...f.status.map((s) => CATEGORY_WORDS[s as Category] ?? o?.statuses.find((x) => x.id === s)?.name));
  if (f.priority) add(' with priority ', f.priority);
  if (f.label.length) add(' labelled ', ...f.label);
  if (f.sprint !== 'all') add(' in ', !f.sprint || f.sprint === 'active' ? 'the active sprint' : f.sprint === 'none' ? 'the backlog' : o?.sprints.find((s) => s.id === f.sprint)?.name);
  if (f.milestone) add(' for ', f.milestone === 'none' ? 'no milestone' : o?.milestones.find((m) => m.id === f.milestone)?.name);
  if (f.field) add(' where ', fieldFilters(o?.fields ?? [], o?.people ?? []).find((x) => x.value === f.field)?.label);
  if (f.dueFrom) add(' due from ', f.dueFrom);
  if (f.dueTo) add(' due by ', f.dueTo);
  if (f.q) add(' matching ', `“${f.q}”`);
  if (f.blocked) add(' that are ', 'blocked');
  if (f.pr) add(' with ', 'an open pull request');
  return out;
}
