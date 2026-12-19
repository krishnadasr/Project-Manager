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

export interface MyDay {
  blocked: WorkItem[];
  due: WorkItem[];
  inReview: WorkItem[];
  readyForQa: WorkItem[];
  open: WorkItem[];
}

export interface Pulse {
  blocked: number;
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
   */
  get(scope: DashboardScope, projectId?: string): Promise<Dashboard> {
    const params: Record<string, string> = { scope, today: localToday() };
    if (projectId) params['projectId'] = projectId;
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
