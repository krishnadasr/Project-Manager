import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

/** Someone's planned hours against the time they have in a period. */
export interface Load {
  planned: number;
  available: number;
  /** Planned share; null when there is work but no time. */
  percent: number | null;
  leaveDays: number;
  /** Open tickets without hours; they count as 0. */
  noEstimate: number;
  over: boolean;
}

export interface Workload {
  /** Mondays. */
  weeks: string[];
  people: { userId: string; name: string; title: string | null; cells: Load[] }[];
}

export interface CellTicket {
  id: string;
  key: string;
  title: string;
  hours: number | null;
  /** Sprint name or due date. */
  why: string;
}

/** Someone who could take a ticket, with their load after taking it. */
export interface AssigneeOption {
  userId: string;
  name: string;
  free: number;
  after: Load;
  onLeave: boolean;
  /** Why it is too much, or null. */
  warning: string | null;
  /** Why they are suggested, or null. */
  reason: string | null;
}

/** A ticket that is not saved yet, for suggestions. */
export interface TicketDraft {
  title: string;
  labels: string;
  hours: number | null;
  dueDate: string;
}

/** Colour of a load: light under 80%, normal to 100%, red above (FR-6.2). */
export type LoadTone = 'light' | 'normal' | 'over' | 'away';

/**
 * Tone of a load.
 * @param l The load.
 */
export function loadTone(l: Load): LoadTone {
  if (l.over) return 'over';
  if (!l.available) return 'away';
  return (l.percent ?? 0) < 80 ? 'light' : 'normal';
}

/** Workload and assignee suggestions (FR-6). */
@Injectable({ providedIn: 'root' })
export class WorkloadApi {
  /** HTTP client for API calls. */
  private readonly http = inject(HttpClient);

  /**
   * People by week.
   * @param q First day, number of weeks, project and team; empty ones are left out.
   */
  weeks(q: { from?: string; weeks?: number; projectId?: string; teamId?: string }): Promise<Workload> {
    return firstValueFrom(this.http.get<Workload>('/api/workload', { params: Object.fromEntries(Object.entries(q).filter(([, v]) => v)) }));
  }

  /**
   * The tickets behind one cell.
   * @param userId The person.
   * @param week Monday.
   */
  cell(userId: string, week: string): Promise<CellTicket[]> {
    return firstValueFrom(this.http.get<CellTicket[]>('/api/workload/cell', { params: { userId, week } }));
  }

  /**
   * Who can take a ticket, suggested people first.
   * @param projectId The project.
   * @param ticket A saved ticket's id, or the draft.
   */
  assignees(projectId: string, ticket: string | TicketDraft): Promise<AssigneeOption[]> {
    const q = typeof ticket === 'string' ? { ticketId: ticket } : { title: ticket.title, labels: ticket.labels, hours: ticket.hours ?? '', dueDate: ticket.dueDate };
    return firstValueFrom(this.http.get<AssigneeOption[]>(`/api/projects/${projectId}/assignees`, { params: Object.fromEntries(Object.entries(q).filter(([, v]) => v !== '')) }));
  }
}
