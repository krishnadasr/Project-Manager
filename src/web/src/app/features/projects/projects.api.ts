import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

export type Template = 'Scrum' | 'Kanban' | 'BugTracking' | 'Generic' | 'Blank';
export type Estimates = 'PointsAndHours' | 'PointsOnly' | 'HoursOnly';
export type Visibility = 'Org' | 'Members';
export type Category = 'ToDo' | 'InProgress' | 'Done';
export type ProjectRole = 'ProjectManager' | 'TeamLead' | 'Developer' | 'Tester' | 'Viewer';

export const PROJECT_ROLES: { value: ProjectRole; label: string }[] = [
  { value: 'ProjectManager', label: 'Project Manager' },
  { value: 'TeamLead', label: 'Team Lead' },
  { value: 'Developer', label: 'Developer' },
  { value: 'Tester', label: 'Tester' },
  { value: 'Viewer', label: 'Viewer' },
];
export const roleLabel = (r: ProjectRole) => PROJECT_ROLES.find((x) => x.value === r)?.label ?? r;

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
}

export interface Status {
  id: string;
  name: string;
  category: Category;
  position: number;
  wipLimit: number | null;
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
  estimates: Estimates;
  visibility: Visibility;
  archivedAt: string | null;
  canDeleteAt: string | null;
  starred: boolean;
  statuses: Status[];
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
  private readonly http = inject(HttpClient);
  private readonly base = '/api/projects';

  list(archived = false): Promise<ProjectRow[]> {
    return firstValueFrom(this.http.get<ProjectRow[]>(this.base, { params: { archived } }));
  }
  get(id: string): Promise<Project> {
    return firstValueFrom(this.http.get<Project>(`${this.base}/${id}`));
  }
  suggestKey(name: string): Promise<{ key: string }> {
    return firstValueFrom(this.http.get<{ key: string }>(`${this.base}/key-suggestion`, { params: { name } }));
  }
  create(body: object): Promise<{ id: string; key: string }> {
    return firstValueFrom(this.http.post<{ id: string; key: string }>(this.base, body));
  }
  update(id: string, body: object): Promise<unknown> {
    return firstValueFrom(this.http.put(`${this.base}/${id}`, body));
  }
  star(id: string, on: boolean): Promise<unknown> {
    return firstValueFrom(on ? this.http.post(`${this.base}/${id}/star`, {}) : this.http.delete(`${this.base}/${id}/star`));
  }
  members(id: string): Promise<ProjectMember[]> {
    return firstValueFrom(this.http.get<ProjectMember[]>(`${this.base}/${id}/members`));
  }
  addMember(id: string, person: Person): Promise<unknown> {
    return firstValueFrom(this.http.post(`${this.base}/${id}/members`, person));
  }
  setRole(id: string, memberId: string, role: ProjectRole): Promise<unknown> {
    return firstValueFrom(this.http.patch(`${this.base}/${id}/members/${memberId}`, { role }));
  }
  removeMember(id: string, memberId: string): Promise<unknown> {
    return firstValueFrom(this.http.delete(`${this.base}/${id}/members/${memberId}`));
  }
  resend(id: string, memberId: string): Promise<unknown> {
    return firstValueFrom(this.http.post(`${this.base}/${id}/members/${memberId}/resend`, {}));
  }
  saveWorkflow(id: string, body: object): Promise<unknown> {
    return firstValueFrom(this.http.put(`${this.base}/${id}/workflow`, body));
  }
  archive(id: string, confirmKey: string): Promise<unknown> {
    return firstValueFrom(this.http.post(`${this.base}/${id}/archive`, { confirmKey }));
  }
  restore(id: string): Promise<unknown> {
    return firstValueFrom(this.http.post(`${this.base}/${id}/restore`, {}));
  }
  deleteForGood(id: string): Promise<unknown> {
    return firstValueFrom(this.http.delete(`${this.base}/${id}`));
  }
  orgPeople(): Promise<OrgPerson[]> {
    return firstValueFrom(this.http.get<OrgPerson[]>('/api/org/members'));
  }
}
