import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { WorkItem } from '../../core/api/work';
import { OrgRole } from '../../core/auth/auth.service';

export interface PersonRef {
  userId: string;
  name: string;
}

/** One row of the directory. */
export interface PersonRow extends PersonRef {
  email: string;
  role: OrgRole;
  title: string | null;
  skills: string[];
  reportsToUserId: string | null;
  manager: string | null;
  teams: { id: string; name: string }[];
  onLeave: boolean;
}

export interface TimeOffDates {
  startDate: string;
  endDate: string;
  halfDay: boolean;
}

/** One person's profile (FR-2.1). */
export interface PersonProfile extends PersonRef {
  email: string;
  role: OrgRole;
  title: string | null;
  skills: string[];
  weeklyHours: number;
  joinedAt: string;
  active: boolean;
  timeZone: string;
  teams: { id: string; name: string; lead: boolean }[];
  manager: PersonRef | null;
  reports: PersonRef[];
  onLeave: boolean;
  /** Coming leave; null when the caller may not see the dates. */
  timeOff: TimeOffDates[] | null;
}

export interface PersonWork {
  open: WorkItem[];
  recent: { at: string; kind: string; fields: string[]; key: string; title: string }[];
}

export interface Team {
  id: string;
  name: string;
  leadUserId: string | null;
  archived: boolean;
  memberIds: string[];
}

export interface MyTimeOff extends TimeOffDates {
  id: string;
  reason: string | null;
}

/** People, teams and time off (FR-2). */
@Injectable({ providedIn: 'root' })
export class PeopleApi {
  /** HTTP client for API calls. */
  private readonly http = inject(HttpClient);

  /** Everyone active in the org. */
  list(): Promise<PersonRow[]> {
    return firstValueFrom(this.http.get<PersonRow[]>('/api/people'));
  }

  /**
   * One profile.
   * @param userId The person.
   */
  get(userId: string): Promise<PersonProfile> {
    return firstValueFrom(this.http.get<PersonProfile>(`/api/people/${userId}`));
  }

  /**
   * Open tickets and recent changes the caller may see.
   * @param userId The person.
   */
  work(userId: string): Promise<PersonWork> {
    return firstValueFrom(this.http.get<PersonWork>(`/api/people/${userId}/work`));
  }

  /**
   * Sets who someone reports to.
   * @param userId The person.
   * @param managerId The manager, or null for nobody.
   */
  setManager(userId: string, managerId: string | null): Promise<unknown> {
    return firstValueFrom(this.http.patch(`/api/org/members/${userId}`, { reportsToUserId: managerId }));
  }

  /** Every team, archived ones last. */
  teams(): Promise<Team[]> {
    return firstValueFrom(this.http.get<Team[]>('/api/org/teams'));
  }

  /**
   * Creates a team, or saves all of it.
   * @param team The team; id null = new.
   */
  saveTeam(team: Omit<Team, 'id'> & { id: string | null }): Promise<unknown> {
    const { id, ...body } = team;
    return firstValueFrom(id ? this.http.put(`/api/org/teams/${id}`, body) : this.http.post('/api/org/teams', body));
  }

  /** The caller's own leave. */
  timeOff(): Promise<MyTimeOff[]> {
    return firstValueFrom(this.http.get<MyTimeOff[]>('/api/me/time-off'));
  }

  /**
   * Adds leave.
   * @param body Dates, half day and private note.
   */
  addTimeOff(body: TimeOffDates & { reason: string | null }): Promise<unknown> {
    return firstValueFrom(this.http.post('/api/me/time-off', body));
  }

  /**
   * Removes leave.
   * @param id The entry.
   */
  removeTimeOff(id: string): Promise<unknown> {
    return firstValueFrom(this.http.delete(`/api/me/time-off/${id}`));
  }

  /**
   * Saves the caller's own profile and time zone.
   * @param body Name, title, skills, weekly hours.
   * @param timeZone IANA time zone.
   */
  async saveMe(body: { name: string; title: string | null; skills: string[]; weeklyHours: number }, timeZone: string): Promise<void> {
    await firstValueFrom(this.http.put('/api/me/profile', body));
    await firstValueFrom(this.http.put('/api/me/time-zone', { timeZone }));
  }
}

