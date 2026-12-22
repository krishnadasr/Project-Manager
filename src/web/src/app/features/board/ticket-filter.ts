import { ParamMap } from '@angular/router';
import { matchesFilter } from '../tickets/custom-fields';
import { TicketRow } from '../tickets/tickets.api';

/**
 * One filter model for board, list, table, calendar and timeline (FR-5.4, FR-11.2), kept in the URL query so every view is a link.
 * The server reads the same keys (Tickets.Application.TicketFilter) for saved-view links and the CSV export.
 */
export interface TicketFilter {
  q: string;
  status: string;
  /** User id, "none" or "me". */
  assignee: string;
  type: string;
  priority: string;
  label: string;
  /** Sprint id, "none" (backlog), "all"; "" = the active sprint (board default). */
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
    q: s('q'), status: s('status'), assignee: s('assignee'), type: s('type'), priority: s('priority'), label: s('label'), sprint: s('sprint'),
    milestone: s('milestone'), field: s('field'), dueFrom: s('dueFrom'), dueTo: s('dueTo'), blocked: p.get('blocked') === '1', pr: p.get('pr') === '1',
  };
}

/**
 * Query params for one filter change ("" / false removes the key).
 * @param change The changed keys.
 */
export function filterParams(change: Partial<TicketFilter>): Record<string, string | null> {
  return Object.fromEntries(Object.entries(change).map(([k, v]) => [k, v === true ? '1' : v ? String(v) : null]));
}

/** Context the filter needs from the page. */
export interface FilterContext {
  me: string | undefined;
  /** The active sprint id, used when the filter names none. */
  activeSprint: string | undefined;
  /** Tickets with an open pull request. */
  openPr: ReadonlySet<string>;
}

/**
 * True when the ticket passes the filter (same rules as the server).
 * @param t The ticket.
 * @param f The filter.
 * @param c Page context.
 */
export function matches(t: TicketRow, f: TicketFilter, c: FilterContext): boolean {
  const q = f.q.trim().toLowerCase();
  const sprint = f.sprint || c.activeSprint || 'all';
  const assignee = f.assignee === 'me' ? c.me : f.assignee;
  return (
    (!f.status || t.statusId === f.status) &&
    (!f.assignee || (f.assignee === 'none' ? !t.assigneeUserId : t.assigneeUserId === assignee)) &&
    (!f.type || t.type === f.type) &&
    (!f.priority || t.priority === f.priority) &&
    (!f.label || t.labels.includes(f.label)) &&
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
