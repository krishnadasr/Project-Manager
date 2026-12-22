import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { CarryOver, Estimates, PointScale } from '../projects/projects.api';
import { TicketType } from '../tickets/tickets.api';

export type SprintStatus = 'Planned' | 'Active' | 'Completed';

export interface BacklogTicket {
  id: string;
  key: string;
  type: TicketType;
  title: string;
  statusId: string;
  statusName: string | null;
  done: boolean;
  assigneeUserId: string | null;
  assigneeName: string | null;
  points: number | null;
  hours: number | null;
  /** Points not on the project's current scale (kept, flagged). */
  offScale: boolean;
  rank: number;
  blocked: boolean;
}

export interface SprintSummary {
  id: string;
  number: number;
  name: string;
  goal: string | null;
  startDate: string;
  endDate: string;
  status: SprintStatus;
}

export interface PlannedSprint extends SprintSummary {
  workingDays: number;
  points: number;
  hours: number;
  donePoints: number;
  tickets: BacklogTicket[];
  /** Planned hours against capacity for each person with time or work in the sprint. */
  load: { userId: string; name: string; planned: number; available: number; percent: number | null; leaveDays: number }[];
}

export interface Backlog {
  estimates: Estimates;
  pointScale: PointScale;
  lengthDays: number;
  carryOver: CarryOver;
  /** Average points done in the last 3 completed sprints; null before the first one. */
  capacity: number | null;
  canPlan: boolean;
  sprints: PlannedSprint[];
  backlog: BacklogTicket[];
}

export interface BurndownDay {
  date: string;
  ideal: number;
  /** Null for days still ahead. */
  actual: number | null;
  /** All work in the sprint that day (burn-up); null for days ahead. */
  scope: number | null;
  working: boolean;
}

export interface ActiveSprint {
  id: string;
  name: string;
  goal: string | null;
  startDate: string;
  endDate: string;
  unit: 'points' | 'hours';
  committed: number;
  done: number;
  remaining: number;
  blocked: number;
  workingDays: number;
  workingDaysLeft: number;
  days: BurndownDay[];
}

/** Thin client for sprints and the backlog (FR-5). */
@Injectable({ providedIn: 'root' })
export class SprintsApi {
  /** HTTP client for API calls. */
  private readonly http = inject(HttpClient);

  /**
   * Open sprints with tickets, and the ranked backlog.
   * @param projectId The project.
   */
  backlog(projectId: string): Promise<Backlog> {
    return firstValueFrom(this.http.get<Backlog>(`/api/projects/${projectId}/backlog`));
  }
  /**
   * Every sprint of the project (board filter).
   * @param projectId The project.
   */
  list(projectId: string): Promise<SprintSummary[]> {
    return firstValueFrom(this.http.get<SprintSummary[]>(`/api/projects/${projectId}/sprints`));
  }
  /**
   * The running sprint with its burndown; null when none.
   * @param projectId The project.
   */
  active(projectId: string): Promise<ActiveSprint | null> {
    return firstValueFrom(this.http.get<ActiveSprint | null>(`/api/projects/${projectId}/sprints/active`));
  }
  /**
   * Plans the next sprint (name, dates and length from the project's settings).
   * @param projectId The project.
   */
  create(projectId: string): Promise<SprintSummary> {
    return firstValueFrom(this.http.post<SprintSummary>(`/api/projects/${projectId}/sprints`, {}));
  }
  /**
   * Saves the Edit sprint dialog.
   * @param projectId The project.
   * @param sprintId The sprint.
   * @param body Name, goal, start and end dates.
   */
  edit(projectId: string, sprintId: string, body: { name: string; goal: string | null; startDate: string; endDate: string }): Promise<unknown> {
    return firstValueFrom(this.http.put(`/api/projects/${projectId}/sprints/${sprintId}`, body));
  }
  /**
   * Planned → Active.
   * @param projectId The project.
   * @param sprintId The sprint.
   */
  start(projectId: string, sprintId: string): Promise<unknown> {
    return firstValueFrom(this.http.post(`/api/projects/${projectId}/sprints/${sprintId}/start`, {}));
  }
  /**
   * Active → Completed; unfinished tickets go where chosen.
   * @param projectId The project.
   * @param sprintId The sprint.
   * @param carryOver Where unfinished tickets go; null = the project's rule.
   */
  complete(projectId: string, sprintId: string, carryOver: CarryOver | null): Promise<{ moved: number; to: string | null }> {
    return firstValueFrom(this.http.post<{ moved: number; to: string | null }>(`/api/projects/${projectId}/sprints/${sprintId}/complete`, { carryOver }));
  }
}

/** ISO date (yyyy-mm-dd) → local Date at midnight. */
export const day = (iso: string) => new Date(`${iso}T00:00:00`);

/** Date → ISO date (yyyy-mm-dd) in local time. */
export const iso = (d: Date) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;

/**
 * Last day (inclusive) of a sprint: start + length − 1, same rule as the server's SprintCalendar.
 * @param start ISO start date.
 * @param lengthDays Length in calendar days.
 */
export const sprintEnd = (start: string, lengthDays: number) => {
  const d = day(start);
  d.setDate(d.getDate() + lengthDays - 1);
  return iso(d);
};

/**
 * Calendar days from start to end, inclusive.
 * @param start ISO start date.
 * @param end ISO end date.
 */
export const lengthDays = (start: string, end: string) => Math.round((day(end).getTime() - day(start).getTime()) / 86_400_000) + 1;

/**
 * Planned work as a share of capacity, rounded; null when there is no capacity yet. Over 100 shows the warning.
 * @param planned Points planned.
 * @param capacity Points the team usually finishes.
 */
export const loadPercent = (planned: number, capacity: number | null) => (capacity ? Math.round((planned / capacity) * 100) : null);

/**
 * Rank for a ticket dropped between two neighbours (the board's midpoint rule); ends get ±1.
 * @param before Rank of the ticket above, if any.
 * @param after Rank of the ticket below, if any.
 */
export const rankBetween = (before: number | undefined, after: number | undefined) =>
  before === undefined && after === undefined ? 1 : before === undefined ? after! - 1 : after === undefined ? before + 1 : (before + after) / 2;
