import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

export interface WorkItem {
  id: string;
  key: string;
  title: string;
  type: string;
  projectId: string;
  projectName: string;
  status: string;
  priority: 'Low' | 'Medium' | 'High' | 'Urgent';
  dueDate: string | null;
  points: number | null;
  blockedReason: string | null;
  blockedAt: string | null;
}

export type Bucket = 'Today' | 'ThisWeek' | 'Later';
export type DayKind = 'Ticket' | 'Review' | 'Qa' | 'Mention' | 'Todo';

/** One row of the combined My Day list (FR-9), ranked by the server. */
export interface DayItem {
  kind: DayKind;
  /** Ticket, notification or to-do id; pins and buckets are saved against it. */
  id: string;
  ticketId: string | null;
  key: string | null;
  title: string;
  projectName: string | null;
  status: string | null;
  priority: WorkItem['priority'];
  dueDate: string | null;
  points: number | null;
  blockedReason: string | null;
  blockedAt: string | null;
  /** Mention: who wrote it and an excerpt. */
  text: string | null;
  /** The ticket project's first Done status. */
  doneStatusId: string | null;
  bucket: Bucket;
  pinned: boolean;
  order: number | null;
}

export interface MyDay {
  blocked: WorkItem[];
  due: WorkItem[];
  inReview: WorkItem[];
  readyForQa: WorkItem[];
  open: WorkItem[];
  /** FR-9: assigned, reviews, QA, unread mentions and private to-dos, ranked, with buckets and pins. */
  items: DayItem[];
  /** Monday of this week (buckets reset after it). */
  weekStart: string;
}

export interface Pulse {
  blocked: number;
  /** Blockers at escalation level 2 (FR-7.2). */
  escalated?: number;
  overdue: number;
  dueToday: number;
}

/**
 * The browser's local date as yyyy-mm-dd ("today" for due dates).
 * @param now The time to use (tests pass one).
 */
export function localToday(now = new Date()): string {
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${now.getFullYear()}-${pad(now.getMonth() + 1)}-${pad(now.getDate())}`;
}

/** Cross-project reads for the signed-in user: My Day and the Pulse strip. */
@Injectable({ providedIn: 'root' })
export class WorkApi {
  /** HTTP client for API calls. */
  private readonly http = inject(HttpClient);

  /** Loads My Day for the signed-in user. */
  myDay(): Promise<MyDay> {
    return firstValueFrom(this.http.get<MyDay>('/api/my-day', { params: { today: localToday() } }));
  }

  /**
   * Saves a pin, order or bucket for one item (bucket applies to this week).
   * @param itemId Ticket, notification or to-do id.
   * @param plan pinned, order and/or bucket.
   */
  plan(itemId: string, plan: { pinned?: boolean; order?: number; bucket?: Bucket }): Promise<unknown> {
    return firstValueFrom(this.http.put(`/api/my-day/items/${itemId}`, plan, { params: { today: localToday() } }));
  }

  /**
   * Adds a private to-do (only you see it).
   * @param title What to do.
   * @param dueDate Due date (yyyy-mm-dd) or null.
   */
  addTodo(title: string, dueDate: string | null): Promise<{ id: string }> {
    return firstValueFrom(this.http.post<{ id: string }>('/api/todos', { title, dueDate }));
  }

  /**
   * Changes a to-do: title, dueDate or done.
   * @param id The to-do.
   * @param changes Fields to change.
   */
  updateTodo(id: string, changes: { title?: string; dueDate?: string | null; done?: boolean }): Promise<unknown> {
    return firstValueFrom(this.http.patch(`/api/todos/${id}`, changes));
  }

  /**
   * Deletes a to-do.
   * @param id The to-do.
   */
  deleteTodo(id: string): Promise<unknown> {
    return firstValueFrom(this.http.delete(`/api/todos/${id}`));
  }

  /**
   * Marks a mention notification read.
   * @param id The notification.
   */
  mentionRead(id: string): Promise<unknown> {
    return firstValueFrom(this.http.post(`/api/notifications/${id}/read`, {}));
  }

  /** Loads the Pulse strip counts. */
  pulse(): Promise<Pulse> {
    return firstValueFrom(this.http.get<Pulse>('/api/pulse', { params: { today: localToday() } }));
  }
}

export type DashboardScope = 'Portfolio' | 'Project' | 'Mine' | 'Team' | 'Reports';

export interface HealthLine {
  factor: 'Slip' | 'Scope' | 'Blockers' | 'Reopens';
  points: number;
  text: string;
}

/** GET /api/projects/{id}/health. score null = not enough data yet. */
export interface Health {
  score: number | null;
  band: string;
  lines: HealthLine[];
  computedAt: string;
  history: { day: string; score: number | null }[];
}

export interface ProjectSummary {
  id: string;
  key: string;
  name: string;
  toDo: number;
  inFlight: number;
  done: number;
  blocked: number;
  overdue: number;
  health: number | null;
  healthBand: string | null;
}

export interface FieldChange {
  field: string;
  from: string | null;
  to: string | null;
}

export interface Dashboard {
  scope: DashboardScope;
  projects: number;
  open: number;
  blocked: number;
  oldestBlockedDays: number;
  overdue: number;
  dueThisWeek: number;
  unassignedDueThisWeek: number;
  doneThisWeek: number;
  projectRows: ProjectSummary[];
  statuses: { name: string; category: 'ToDo' | 'InProgress' | 'Done'; count: number }[];
  blockedList: WorkItem[];
  dueList: WorkItem[];
  workload: { userId: string | null; name: string; open: number; points: number; overdue: number; blocked: number; sprintPoints: number; sprintHours: number }[];
  blockedAges: { label: string; count: number }[];
  people: number;
  hasReports: boolean;
  activity: { ticketId: string; key: string; title: string; actorName: string; kind: string; changes: FieldChange[]; at: string }[];
}

/** Super Dashboard reads (FR-8). */
@Injectable({ providedIn: 'root' })
export class DashboardApi {
  /** HTTP client for API calls. */
  private readonly http = inject(HttpClient);

  /**
   * Loads the dashboard.
   * @param scope Portfolio, Mine or Project.
   * @param projectId The project, for the Project scope.
   * @param teamId Only this team's work.
   */
  get(scope: DashboardScope, projectId?: string, teamId?: string): Promise<Dashboard> {
    const params: Record<string, string> = { scope, today: localToday() };
    if (projectId) params['projectId'] = projectId;
    if (teamId) params['teamId'] = teamId;
    return firstValueFrom(this.http.get<Dashboard>('/api/dashboard', { params }));
  }

  /**
   * Loads a project's health score and trend.
   * @param projectId The project.
   */
  health(projectId: string): Promise<Health> {
    return firstValueFrom(this.http.get<Health>(`/api/projects/${projectId}/health`));
  }
}
