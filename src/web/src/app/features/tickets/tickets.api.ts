import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { Status } from '../projects/projects.api';
import type { CustomField, FieldValues } from './custom-fields';

export type TicketType = 'Story' | 'Task' | 'Bug' | 'SubTask';
export type Priority = 'Low' | 'Medium' | 'High' | 'Urgent';
export type Severity = 'Minor' | 'Major' | 'Critical' | 'Blocker';

/** Ticket types with display labels. */
export const TYPES: { value: TicketType; label: string }[] = [
  { value: 'Story', label: 'Story' },
  { value: 'Task', label: 'Task' },
  { value: 'Bug', label: 'Bug' },
  { value: 'SubTask', label: 'Sub-task' },
];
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
  parentId: string | null;
  blockedReason?: string | null;
  blockedAt?: string | null;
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
  createdAt: string;
  parent: { id: string; key: string; title: string } | null;
  subTasks: { id: string; key: string; title: string; statusId: string; assigneeUserId: string | null }[];
  statuses: Status[];
  people: Person[];
  permissions: string[];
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
   * Open tickets per project.
   * @param projectIds Projects to count.
   */
  openCounts(projectIds: string[]): Promise<Record<string, number>> {
    return firstValueFrom(this.http.get<Record<string, number>>('/api/tickets/open-counts', { params: { projectIds: projectIds.join(',') } }));
  }
}
