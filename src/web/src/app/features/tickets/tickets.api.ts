import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { Status } from '../projects/projects.api';

export type TicketType = 'Story' | 'Task' | 'Bug' | 'SubTask';
export type Priority = 'Low' | 'Medium' | 'High' | 'Urgent';
export type Severity = 'Minor' | 'Major' | 'Critical' | 'Blocker';

export const TYPES: { value: TicketType; label: string }[] = [
  { value: 'Story', label: 'Story' },
  { value: 'Task', label: 'Task' },
  { value: 'Bug', label: 'Bug' },
  { value: 'SubTask', label: 'Sub-task' },
];
export const PRIORITIES: Priority[] = ['Low', 'Medium', 'High', 'Urgent'];
export const SEVERITIES: Severity[] = ['Minor', 'Major', 'Critical', 'Blocker'];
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
  private readonly http = inject(HttpClient);

  list(projectId: string): Promise<TicketRow[]> {
    return firstValueFrom(this.http.get<TicketRow[]>(`/api/projects/${projectId}/tickets`));
  }
  create(projectId: string, body: object): Promise<{ id: string; key: string }> {
    return firstValueFrom(this.http.post<{ id: string; key: string }>(`/api/projects/${projectId}/tickets`, body));
  }
  get(key: string): Promise<Ticket> {
    return firstValueFrom(this.http.get<Ticket>(`/api/tickets/${encodeURIComponent(key)}`));
  }
  update(id: string, changes: object): Promise<unknown> {
    return firstValueFrom(this.http.patch(`/api/tickets/${id}`, changes));
  }
  qa(id: string, result: 'Pass' | 'Fail', note?: string): Promise<unknown> {
    return firstValueFrom(this.http.post(`/api/tickets/${id}/qa`, { result, note }));
  }
  activity(id: string): Promise<Activity[]> {
    return firstValueFrom(this.http.get<Activity[]>(`/api/tickets/${id}/activity`));
  }
  openCounts(projectIds: string[]): Promise<Record<string, number>> {
    return firstValueFrom(this.http.get<Record<string, number>>('/api/tickets/open-counts', { params: { projectIds: projectIds.join(',') } }));
  }
}
