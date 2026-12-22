import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { localToday } from '../../core/api/work';
import { Status } from '../projects/projects.api';
import { Priority, TicketType } from '../tickets/tickets.api';

export type MilestoneStatus = 'Planned' | 'Active' | 'Released' | 'Done' | 'Missed';
export type MilestoneType = 'Milestone' | 'Release';

export interface MilestoneProgress {
  total: number;
  done: number;
  totalPoints: number;
  donePoints: number;
  overdue: number;
  openBugs: number;
}

export interface Milestone {
  id: string;
  name: string;
  description: string | null;
  targetDate: string | null;
  /** As shown: Missed when the target date passed while planned or active. */
  status: MilestoneStatus;
  /** As saved (never Missed). */
  savedStatus: Exclude<MilestoneStatus, 'Missed'>;
  type: MilestoneType;
  versionTag: string | null;
  progress: MilestoneProgress;
  /** Pass rate of its newest test run, one decimal; null = no run yet. */
  testsPassed: number | null;
}

export interface MilestoneDetail {
  milestone: Milestone;
  tickets: { id: string; key: string; type: TicketType; title: string; statusId: string; assigneeUserId: string | null; priority: Priority; points: number | null; dueDate: string | null; done: boolean }[];
  statuses: Status[];
}

/** Form values for create and edit. */
export interface MilestoneForm {
  name: string;
  description: string | null;
  targetDate: string | null;
  status: Exclude<MilestoneStatus, 'Missed'>;
  type: MilestoneType;
  versionTag: string | null;
}

/** Statuses a user can pick (Missed comes from the date). */
export const MILESTONE_STATUSES: Exclude<MilestoneStatus, 'Missed'>[] = ['Planned', 'Active', 'Released', 'Done'];

/** Milestones and releases of a project (FR-3.4). */
@Injectable({ providedIn: 'root' })
export class MilestonesApi {
  /** HTTP client for API calls. */
  private readonly http = inject(HttpClient);

  /**
   * A project's milestones with progress.
   * @param projectId The project.
   */
  list(projectId: string): Promise<Milestone[]> {
    return firstValueFrom(this.http.get<Milestone[]>(`/api/projects/${projectId}/milestones`, { params: { today: localToday() } }));
  }
  /**
   * One milestone with its tickets.
   * @param projectId The project.
   * @param id The milestone.
   */
  get(projectId: string, id: string): Promise<MilestoneDetail> {
    return firstValueFrom(this.http.get<MilestoneDetail>(`/api/projects/${projectId}/milestones/${id}`, { params: { today: localToday() } }));
  }
  /**
   * Creates a milestone or release.
   * @param projectId The project.
   * @param form The values.
   */
  create(projectId: string, form: MilestoneForm): Promise<{ id: string }> {
    return firstValueFrom(this.http.post<{ id: string }>(`/api/projects/${projectId}/milestones`, form));
  }
  /**
   * Saves every field.
   * @param projectId The project.
   * @param id The milestone.
   * @param form The values.
   */
  update(projectId: string, id: string, form: MilestoneForm): Promise<unknown> {
    return firstValueFrom(this.http.put(`/api/projects/${projectId}/milestones/${id}`, form));
  }
  /**
   * Deletes it; its tickets stay.
   * @param projectId The project.
   * @param id The milestone.
   */
  remove(projectId: string, id: string): Promise<unknown> {
    return firstValueFrom(this.http.delete(`/api/projects/${projectId}/milestones/${id}`));
  }
}
