import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

export type Template = 'Scrum' | 'Kanban' | 'BugTracking' | 'Generic' | 'Blank';
export type Estimates = 'PointsAndHours' | 'PointsOnly' | 'HoursOnly';
export type Visibility = 'Org' | 'Members';
export type Category = 'ToDo' | 'InProgress' | 'Done';
export type Weekday = 'Sunday' | 'Monday' | 'Tuesday' | 'Wednesday' | 'Thursday' | 'Friday' | 'Saturday';
export type CarryOver = 'Ask' | 'NextSprint' | 'Backlog';
export type PointScale = 'Fibonacci' | 'Linear' | 'TShirt';
export type ProjectRole = 'ProjectManager' | 'TeamLead' | 'Developer' | 'Tester' | 'Viewer';

/** Project roles with display labels. */
export const PROJECT_ROLES: { value: ProjectRole; label: string }[] = [
  { value: 'ProjectManager', label: 'Project Manager' },
  { value: 'TeamLead', label: 'Team Lead' },
  { value: 'Developer', label: 'Developer' },
  { value: 'Tester', label: 'Tester' },
  { value: 'Viewer', label: 'Viewer' },
];
/**
 * Display label for a project role.
 * @param r The role.
 */
export const roleLabel = (r: ProjectRole) => PROJECT_ROLES.find((x) => x.value === r)?.label ?? r;

/** Status categories with display labels. */
export const CATEGORIES: { value: Category; label: string }[] = [
  { value: 'ToDo', label: 'To do' },
  { value: 'InProgress', label: 'In progress' },
  { value: 'Done', label: 'Done' },
];

export interface ProjectRow {
  id: string;
  key: string;
  name: string;
  leadUserId: string | null;
  leadName: string | null;
  members: number;
  starred: boolean;
  archivedAt: string | null;
  permissions: string[];
  /** The sample project with demo data. */
  isSample?: boolean;
}

export interface Status {
  id: string;
  name: string;
  category: Category;
  position: number;
  wipLimit: number | null;
}

/** A project template with the statuses a new project gets (built-in, or the org's own). */
export interface WorkflowTemplate {
  template: Template;
  custom: boolean;
  statuses: { name: string; category: Category }[];
}

export interface Project {
  id: string;
  key: string;
  name: string;
  description: string | null;
  template: Template;
  leadUserId: string | null;
  startDate: string | null;
  targetEnd: string | null;
  sprintLengthWeeks: number;
  /** Custom length in days; null = weeks. */
  sprintCustomDays: number | null;
  /** Default length of a new sprint in days. */
  sprintLengthDays: number;
  sprintStartDay: Weekday;
  workingDays: Weekday[];
  /** ISO dates. */
  holidays: string[];
  sprintNamePattern: string;
  carryOver: CarryOver;
  /** Working days and holidays follow the organization. */
  inheritCalendar: boolean;
  /** Share of the working time that goes to tickets, 0.1 to 1. */
  focusFactor: number;
  /** A sprint starts only when its tickets have points. */
  requirePoints: boolean;
  estimates: Estimates;
  pointScale: PointScale;
  /** Point values the scale allows. */
  pointValues: number[];
  visibility: Visibility;
  /** IANA time zone where the project's day starts (burndown, dated folders). */
  timeZone: string;
  /** FR-7.2: blocked this many working days → level 1 (2× → level 2). */
  escalateAfterDays: number;
  archivedAt: string | null;
  canDeleteAt: string | null;
  starred: boolean;
  statuses: Status[];
  /** The sample project with demo data. */
  isSample?: boolean;
  myRole: ProjectRole | null;
  orgRole: string;
  permissions: string[];
}

export interface ProjectMember {
  id: string;
  userId: string | null;
  name: string;
  email: string;
  role: ProjectRole;
  pending: boolean;
  /** Deactivated in the org; the seat stays for the history. */
  deactivated?: boolean;
}

export interface OrgPerson {
  userId: string;
  name: string;
  email: string;
}

export interface Person {
  userId?: string;
  email?: string;
  role: ProjectRole;
}

/** Thin client for /api/projects. */
@Injectable({ providedIn: 'root' })
export class ProjectsApi {
  /** HTTP client for API calls. */
  private readonly http = inject(HttpClient);
  /** Base URL of the projects API. */
  private readonly base = '/api/projects';

  /**
   * Projects the user can see.
   * @param archived True for archived projects.
   */
  list(archived = false): Promise<ProjectRow[]> {
    return firstValueFrom(this.http.get<ProjectRow[]>(this.base, { params: { archived } }));
  }
  /**
   * One project with its statuses and permissions.
   * @param id The project id.
   */
  get(id: string): Promise<Project> {
    return firstValueFrom(this.http.get<Project>(`${this.base}/${id}`));
  }
  /** Every template with its starting statuses. */
  templates(): Promise<WorkflowTemplate[]> {
    return firstValueFrom(this.http.get<WorkflowTemplate[]>(`${this.base}/templates`));
  }
  /**
   * A free key suggested from the name.
   * @param name The project name.
   */
  suggestKey(name: string): Promise<{ key: string }> {
    return firstValueFrom(this.http.get<{ key: string }>(`${this.base}/key-suggestion`, { params: { name } }));
  }
  /**
   * Creates a project.
   * @param body The create form values.
   */
  create(body: object): Promise<{ id: string; key: string }> {
    return firstValueFrom(this.http.post<{ id: string; key: string }>(this.base, body));
  }
  /**
   * Saves project details.
   * @param id The project id.
   * @param body The settings form values.
   */
  update(id: string, body: object): Promise<unknown> {
    return firstValueFrom(this.http.put(`${this.base}/${id}`, body));
  }
  /**
   * Stars or unstars a project.
   * @param id The project id.
   * @param on True to star.
   */
  star(id: string, on: boolean): Promise<unknown> {
    return firstValueFrom(on ? this.http.post(`${this.base}/${id}/star`, {}) : this.http.delete(`${this.base}/${id}/star`));
  }
  /**
   * The project's seats.
   * @param id The project id.
   */
  members(id: string): Promise<ProjectMember[]> {
    return firstValueFrom(this.http.get<ProjectMember[]>(`${this.base}/${id}/members`));
  }
  /**
   * Adds an org member, or invites an email.
   * @param id The project id.
   * @param person User id or email, and role.
   */
  addMember(id: string, person: Person): Promise<unknown> {
    return firstValueFrom(this.http.post(`${this.base}/${id}/members`, person));
  }
  /**
   * Adds everyone of a team who is not in the project yet.
   * @param id The project id.
   * @param teamId The team.
   * @param role Role for the new people.
   */
  addTeam(id: string, teamId: string, role: ProjectRole): Promise<{ added: number }> {
    return firstValueFrom(this.http.post<{ added: number }>(`${this.base}/${id}/members/team`, { teamId, role }));
  }
  /**
   * Changes a seat's role.
   * @param id The project id.
   * @param memberId The seat id.
   * @param role The new role.
   */
  setRole(id: string, memberId: string, role: ProjectRole): Promise<unknown> {
    return firstValueFrom(this.http.patch(`${this.base}/${id}/members/${memberId}`, { role }));
  }
  /**
   * Removes a seat.
   * @param id The project id.
   * @param memberId The seat id.
   */
  removeMember(id: string, memberId: string): Promise<unknown> {
    return firstValueFrom(this.http.delete(`${this.base}/${id}/members/${memberId}`));
  }
  /**
   * Sends a pending seat's invite again.
   * @param id The project id.
   * @param memberId The seat id.
   */
  resend(id: string, memberId: string): Promise<unknown> {
    return firstValueFrom(this.http.post(`${this.base}/${id}/members/${memberId}/resend`, {}));
  }
  /**
   * Saves the Sprints tab (length, start day, working days, holidays, name pattern, carry-over).
   * @param id The project id.
   * @param body The tab's fields.
   */
  saveSprintSettings(id: string, body: object): Promise<unknown> {
    return firstValueFrom(this.http.put(`${this.base}/${id}/sprint-settings`, body));
  }
  /**
   * Saves the Estimation tab (old ticket points are kept; off-scale values are flagged).
   * @param id The project id.
   * @param body Estimate mode and point scale.
   */
  saveEstimation(id: string, body: { estimates: Estimates; pointScale: PointScale; requirePoints: boolean }): Promise<unknown> {
    return firstValueFrom(this.http.put(`${this.base}/${id}/estimation`, body));
  }
  /**
   * Saves the status list.
   * @param id The project id.
   * @param body Ordered statuses and deletions.
   */
  saveWorkflow(id: string, body: object): Promise<unknown> {
    return firstValueFrom(this.http.put(`${this.base}/${id}/workflow`, body));
  }
  /**
   * Archives a project.
   * @param id The project id.
   * @param confirmKey The project key, typed to confirm.
   */
  archive(id: string, confirmKey: string): Promise<unknown> {
    return firstValueFrom(this.http.post(`${this.base}/${id}/archive`, { confirmKey }));
  }
  /**
   * Restores an archived project.
   * @param id The project id.
   */
  restore(id: string): Promise<unknown> {
    return firstValueFrom(this.http.post(`${this.base}/${id}/restore`, {}));
  }
  /**
   * Deletes an archived project for good.
   * @param id The project id.
   */
  deleteForGood(id: string): Promise<unknown> {
    return firstValueFrom(this.http.delete(`${this.base}/${id}`));
  }
  /** Everyone in the org (to add to projects). */
  orgPeople(): Promise<OrgPerson[]> {
    return firstValueFrom(this.http.get<OrgPerson[]>('/api/org/members'));
  }
}
