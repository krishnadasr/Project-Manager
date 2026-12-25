import { ParamMap, convertToParamMap } from '@angular/router';
import { matchesFilter } from '../tickets/custom-fields';
import { TicketRow } from '../tickets/tickets.api';

/**
 * One filter model for board, list, table, calendar and timeline (FR-5.4, FR-11.2), kept in the URL query so every view is a link.
 * The server reads the same keys (Tickets.Application.TicketFilter) for saved-view links and the CSV export.
 */
export interface TicketFilter {
  q: string;
  /** Status ids or categories (a filter over several projects); empty = all. status, assignee, type and label match any of their values and repeat in the URL (label=a&label=b). */
  status: string[];
  /** User ids, "none" or "me". */
  assignee: string[];
  type: string[];
  priority: string;
  label: string[];
  /** Sprint id, "none" (backlog), "all", "active"; "" = the active sprint (board default). */
  sprint: string;
  /** Milestone id or "none". */
  milestone: string;
  /** "fieldId|value". */
  field: string;
  dueFrom: string;
  dueTo: string;
  blocked: boolean;
  /** Has an open pull request. */
  pr: boolean;
}

/** Query keys of the filter, in URL order. */
export const FILTER_KEYS = ['q', 'status', 'assignee', 'type', 'priority', 'label', 'sprint', 'milestone', 'field', 'dueFrom', 'dueTo', 'blocked', 'pr'] as const;

/**
 * Reads the filter from the URL query.
 * @param p The route's query params.
 */
export function readFilter(p: ParamMap): TicketFilter {
  const s = (k: string) => p.get(k) ?? '';
  return {
    q: s('q'), status: p.getAll('status'), assignee: p.getAll('assignee'), type: p.getAll('type'), priority: s('priority'), label: p.getAll('label'), sprint: s('sprint'),
    milestone: s('milestone'), field: s('field'), dueFrom: s('dueFrom'), dueTo: s('dueTo'), blocked: p.get('blocked') === '1', pr: p.get('pr') === '1',
  };
}

/**
 * Query params for one filter change ("", [] and false remove the key).
 * @param change The changed keys.
 */
export function filterParams(change: Partial<TicketFilter>): Record<string, string | string[] | null> {
  return Object.fromEntries(Object.entries(change).map(([k, v]) => [k, Array.isArray(v) ? (v.length ? v : null) : v === true ? '1' : v ? String(v) : null]));
}

/**
 * The filter of a saved URL query.
 * @param query The query, without "?".
 */
export function parseFilter(query: string): TicketFilter {
  const p = new URLSearchParams(query);
  return readFilter(convertToParamMap(Object.fromEntries([...p.keys()].map((k) => [k, p.getAll(k)]))));
}

/**
 * A filter as a URL query.
 * @param f The filter.
 * @param base Query whose other keys (view, columns, swimlanes) stay.
 */
export function filterQuery(f: TicketFilter, base = ''): string {
  const p = new URLSearchParams(base);
  for (const k of FILTER_KEYS) p.delete(k);
  for (const [k, v] of Object.entries(filterParams(f))) for (const x of v === null ? [] : [v].flat()) p.append(k, x);
  return p.toString();
}

/** Context the filter needs from the page. */
export interface FilterContext {
  me: string | undefined;
  /** The active sprint id, used when the filter names none. */
  activeSprint: string | undefined;
  /** Tickets with an open pull request. */
  openPr: ReadonlySet<string>;
  /** Status id → category. */
  categories?: ReadonlyMap<string, string>;
}

/**
 * True when the ticket passes the filter (same rules as the server).
 * @param t The ticket.
 * @param f The filter.
 * @param c Page context.
 */
export function matches(t: TicketRow, f: TicketFilter, c: FilterContext): boolean {
  const q = f.q.trim().toLowerCase();
  const sprint = f.sprint === 'active' ? (c.activeSprint ?? '-') : f.sprint || c.activeSprint || 'all';
  return (
    (!f.status.length || f.status.includes(t.statusId) || f.status.includes(c.categories?.get(t.statusId) ?? '')) &&
    (!f.assignee.length || f.assignee.some((a) => (a === 'none' ? !t.assigneeUserId : t.assigneeUserId === (a === 'me' ? c.me : a)))) &&
    (!f.type.length || f.type.includes(t.type)) &&
    (!f.priority || t.priority === f.priority) &&
    (!f.label.length || t.labels.some((l) => f.label.includes(l))) &&
    (sprint === 'all' || (sprint === 'none' ? !t.sprintId : t.sprintId === sprint)) &&
    (!f.milestone || (f.milestone === 'none' ? !t.milestoneId : t.milestoneId === f.milestone)) &&
    (!f.dueFrom || (!!t.dueDate && t.dueDate >= f.dueFrom)) &&
    (!f.dueTo || (!!t.dueDate && t.dueDate <= f.dueTo)) &&
    (!f.blocked || !!t.blockedReason) &&
    (!f.pr || c.openPr.has(t.id)) &&
    matchesFilter(t.fields, f.field) &&
    (!q || t.title.toLowerCase().includes(q) || t.key.toLowerCase().includes(q))
  );
}
