import { HttpClient } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { Status } from '../projects/projects.api';
import type { CustomField, FieldValues } from './custom-fields';

export type TicketType = 'Story' | 'Task' | 'Bug' | 'SubTask' | 'Epic';
export type LinkType = 'Relates' | 'Duplicates' | 'DuplicatedBy' | 'Blocks' | 'BlockedBy';
export type Priority = 'Low' | 'Medium' | 'High' | 'Urgent';
export type Severity = 'Minor' | 'Major' | 'Critical' | 'Blocker';

/** Ticket types with display labels. */
export const TYPES: { value: TicketType; label: string }[] = [
  { value: 'Story', label: 'Story' },
  { value: 'Task', label: 'Task' },
  { value: 'Bug', label: 'Bug' },
  { value: 'SubTask', label: 'Sub-task' },
  { value: 'Epic', label: 'Epic' },
];
/** Link types you can add, with the phrase shown for each side. */
export const LINK_TYPES: { value: LinkType; label: string }[] = [
  { value: 'Relates', label: 'relates to' },
  { value: 'Duplicates', label: 'duplicates' },
  { value: 'DuplicatedBy', label: 'is duplicated by' },
  { value: 'Blocks', label: 'blocks' },
  { value: 'BlockedBy', label: 'is blocked by' },
];
/**
 * Phrase for a link type.
 * @param t The link type.
 */
export const linkLabel = (t: LinkType) => LINK_TYPES.find((x) => x.value === t)?.label ?? t;
/** Priority options, lowest first. */
export const PRIORITIES: Priority[] = ['Low', 'Medium', 'High', 'Urgent'];
/** Bug severity options, mildest first. */
export const SEVERITIES: Severity[] = ['Minor', 'Major', 'Critical', 'Blocker'];
/**
 * Display label for a ticket type.
 * @param t The type.
 */
export const typeLabel = (t: TicketType) => TYPES.find((x) => x.value === t)?.label ?? t;

export interface Person {
  userId: string;
  name: string;
  /** False once deactivated: still shown on old work, not offered for new. */
  active?: boolean;
}

export interface TicketRow {
  id: string;
  key: string;
  type: TicketType;
  title: string;
  statusId: string;
  /** Sprint it is planned in; null = backlog. */
  sprintId: string | null;
  rank: number;
  assigneeUserId: string | null;
  priority: Priority;
  points: number | null;
  hours: number | null;
  labels: string[];
  dueDate: string | null;
  /** Optional start date (timeline). */
  startDate?: string | null;
  /** The ticket blocking this one (timeline arrows). */
  blockedByTicketId?: string | null;
  parentId: string | null;
  /** Milestone or release. */
  milestoneId?: string | null;
  /** Checklist progress; null when there is none. */
  checklist?: { done: number; total: number } | null;
  blockedReason?: string | null;
  blockedAt?: string | null;
  /** FR-7.2: 0 none, 1 or 2 escalated. */
  escalationLevel?: number;
  /** Custom field values (field id → value). */
  fields?: FieldValues | null;
}

export interface Ticket {
  id: string;
  key: string;
  projectId: string;
  projectKey: string;
  projectName: string;
  isArchived: boolean;
  type: TicketType;
  title: string;
  description: string | null;
  statusId: string;
  assigneeUserId: string | null;
  priority: Priority;
  points: number | null;
  hours: number | null;
  labels: string[];
  /** Optional start date (timeline). */
  startDate?: string | null;
  dueDate: string | null;
  steps: string | null;
  expected: string | null;
  actual: string | null;
  environment: string | null;
  severity: Severity | null;
  /** Custom field values (field id → value). */
  fields: FieldValues | null;
  /** Live custom fields that apply to this ticket's type. */
  customFields: CustomField[];
  blockedReason: string | null;
  blockedAt: string | null;
  blockedBy: { id: string; key: string; title: string } | null;
  /** FR-7.2: 0 none, 1 or 2 escalated. */
  escalationLevel?: number;
  createdAt: string;
  parent: { id: string; key: string; title: string; type?: TicketType } | null;
  /** Children: sub-tasks of a story/task/bug, or the stories, tasks and bugs of an epic. */
  subTasks: { id: string; key: string; title: string; type?: TicketType; statusId: string; assigneeUserId: string | null }[];
  /** Children done / total and their points. */
  progress?: { done: number; total: number; donePoints: number; totalPoints: number };
  milestoneId?: string | null;
  milestones?: { id: string; name: string; type: 'Milestone' | 'Release' }[];
  links?: TicketLink[];
  checklist?: ChecklistItem[];
  watching?: boolean;
  watchers?: { userId: string; name: string | null; reviewer: boolean }[];
  statuses: Status[];
  people: Person[];
  permissions: string[];
}

export interface TicketLink {
  id: string;
  type: LinkType;
  ticket: { id: string; key: string; title: string };
}

export interface ChecklistItem {
  id: string;
  text: string;
  done: boolean;
  rank: number;
}

/** Bulk edit result: how many changed, and which were skipped and why. */
export interface BulkResult {
  changed: number;
  skipped: { id: string; key: string | null; reason: string }[];
}

export interface Activity {
  id: string;
  actorName: string;
  kind: 'Created' | 'Changed';
  changes: { field: string; from: string | null; to: string | null }[];
  at: string;
}

@Injectable({ providedIn: 'root' })
export class TicketsApi {
  /** HTTP client for API calls. */
  private readonly http = inject(HttpClient);
  /** Bumped after each new ticket, so open lists refresh wherever it was created from. */
  readonly created = signal(0);
  /** The open board and the sprint it shows; a new ticket for that project joins the sprint. Null when no board is open. */
  readonly board = signal<{ projectId: string; sprintId?: string } | null>(null);

  /**
   * A project's tickets.
   * @param projectId The project id.
   */
  list(projectId: string): Promise<TicketRow[]> {
    return firstValueFrom(this.http.get<TicketRow[]>(`/api/projects/${projectId}/tickets`));
  }
  /**
   * Creates a ticket.
   * @param projectId The project id.
   * @param body The form values.
   */
  create(projectId: string, body: object): Promise<{ id: string; key: string }> {
    return firstValueFrom(this.http.post<{ id: string; key: string }>(`/api/projects/${projectId}/tickets`, body));
  }
  /**
   * One ticket by key, e.g. "MA-142".
   * @param key The ticket key.
   */
  get(key: string): Promise<Ticket> {
    return firstValueFrom(this.http.get<Ticket>(`/api/tickets/${encodeURIComponent(key)}`));
  }
  /**
   * Saves changed fields only.
   * @param id The ticket id.
   * @param changes Fields to change.
   */
  update(id: string, changes: object): Promise<unknown> {
    return firstValueFrom(this.http.patch(`/api/tickets/${id}`, changes));
  }
  /**
   * Records a QA pass or fail.
   * @param id The ticket id.
   * @param result Pass or Fail.
   * @param note Why it failed (required for Fail).
   */
  qa(id: string, result: 'Pass' | 'Fail', note?: string): Promise<unknown> {
    return firstValueFrom(this.http.post(`/api/tickets/${id}/qa`, { result, note }));
  }
  /**
   * The ticket's history.
   * @param id The ticket id.
   */
  activity(id: string): Promise<Activity[]> {
    return firstValueFrom(this.http.get<Activity[]>(`/api/tickets/${id}/activity`));
  }
  /**
   * Links this ticket to another by key; the server adds the reverse side.
   * @param id The ticket id.
   * @param type How this ticket relates to the other.
   * @param key The other ticket's key.
   * @param closeDuplicate With "duplicates": close this ticket too.
   */
  addLink(id: string, type: LinkType, key: string, closeDuplicate = false): Promise<unknown> {
    return firstValueFrom(this.http.post(`/api/tickets/${id}/links`, { type, key, closeDuplicate }));
  }
  /**
   * Removes a link (both sides).
   * @param id The ticket id.
   * @param linkId The link id.
   */
  removeLink(id: string, linkId: string): Promise<unknown> {
    return firstValueFrom(this.http.delete(`/api/tickets/${id}/links/${linkId}`));
  }
  /**
   * Adds a checklist item.
   * @param id The ticket id.
   * @param text The item.
   */
  addItem(id: string, text: string): Promise<ChecklistItem> {
    return firstValueFrom(this.http.post<ChecklistItem>(`/api/tickets/${id}/checklist`, { text }));
  }
  /**
   * Edits, ticks or reorders a checklist item.
   * @param id The ticket id.
   * @param itemId The item id.
   * @param changes text, done and/or rank.
   */
  editItem(id: string, itemId: string, changes: Partial<Pick<ChecklistItem, 'text' | 'done' | 'rank'>>): Promise<unknown> {
    return firstValueFrom(this.http.patch(`/api/tickets/${id}/checklist/${itemId}`, changes));
  }
  /**
   * Deletes a checklist item.
   * @param id The ticket id.
   * @param itemId The item id.
   */
  removeItem(id: string, itemId: string): Promise<unknown> {
    return firstValueFrom(this.http.delete(`/api/tickets/${id}/checklist/${itemId}`));
  }
  /**
   * Starts or stops watching.
   * @param id The ticket id.
   * @param on True to watch.
   */
  watch(id: string, on: boolean): Promise<unknown> {
    return firstValueFrom(on ? this.http.post(`/api/tickets/${id}/watch`, {}) : this.http.delete(`/api/tickets/${id}/watch`));
  }
  /**
   * Adds a member as a watcher, or asks them to review.
   * @param id The ticket id.
   * @param userId The member.
   * @param reviewer Ask them to review.
   */
  addWatcher(id: string, userId: string, reviewer: boolean): Promise<unknown> {
    return firstValueFrom(this.http.post(`/api/tickets/${id}/watchers`, { userId, reviewer }));
  }
  /**
   * Removes a watcher or reviewer.
   * @param id The ticket id.
   * @param userId The member.
   */
  removeWatcher(id: string, userId: string): Promise<unknown> {
    return firstValueFrom(this.http.delete(`/api/tickets/${id}/watchers/${userId}`));
  }
  /**
   * Bulk edit: the server checks each ticket.
   * @param ids Ticket ids.
   * @param changes Fields to set.
   */
  bulk(ids: string[], changes: object): Promise<BulkResult> {
    return firstValueFrom(this.http.post<BulkResult>('/api/tickets/bulk', { ids, changes }));
  }
  /**
   * Clones a ticket in its project.
   * @param id The ticket id.
   * @param subTasks Copy its sub-tasks.
   * @param attachments Link the same attachments.
   */
  clone(id: string, subTasks: boolean, attachments: boolean): Promise<{ id: string; key: string }> {
    return firstValueFrom(this.http.post<{ id: string; key: string }>(`/api/tickets/${id}/clone`, { subTasks, attachments }));
  }
  /**
   * Moves a ticket (and its sub-tasks) to another project.
   * @param id The ticket id.
   * @param projectId The target project.
   */
  move(id: string, projectId: string): Promise<{ id: string; key: string }> {
    return firstValueFrom(this.http.post<{ id: string; key: string }>(`/api/tickets/${id}/move`, { projectId }));
  }
  /**
   * Open tickets per project.
   * @param projectIds Projects to count.
   */
  openCounts(projectIds: string[]): Promise<Record<string, number>> {
    return firstValueFrom(this.http.get<Record<string, number>>('/api/tickets/open-counts', { params: { projectIds: projectIds.join(',') } }));
  }
}
