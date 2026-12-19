import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

export interface TimeEntry {
  id: string;
  userId: string;
  userName: string;
  day: string;
  minutes: number;
  note: string | null;
  canEdit: boolean;
}

/** GET /api/tickets/{id}/time. */
export interface TicketTime {
  estimateHours: number | null;
  loggedMinutes: number;
  canLog: boolean;
  entries: TimeEntry[];
}

/** One of my entries on the Timesheet page. key/title are null when I can no longer see the project. */
export interface WeekEntry {
  id: string;
  ticketId: string;
  day: string;
  minutes: number;
  note: string | null;
  key: string | null;
  title: string | null;
}

/** The running timer. */
export interface RunningTimer {
  ticketId: string;
  startedAt: string;
  key: string | null;
  title: string | null;
}

/**
 * "1h 30m", "1h", "45m", "1.5h", "1:30" or a bare number of hours → minutes. Null when it can't be read or is 0.
 * @param text What the user typed.
 */
export function parseDuration(text: string): number | null {
  const s = text.trim().toLowerCase().replace(',', '.');
  let minutes: number;
  const clock = /^(\d+):([0-5]\d)$/.exec(s);
  const units = /^(?:(\d+(?:\.\d+)?)\s*h)?\s*(?:(\d+)\s*m)?$/.exec(s);
  if (clock) minutes = Number(clock[1]) * 60 + Number(clock[2]);
  else if (/^\d+(\.\d+)?$/.test(s)) minutes = Number(s) * 60;
  else if (units && (units[1] || units[2])) minutes = Number(units[1] ?? 0) * 60 + Number(units[2] ?? 0);
  else return null;
  minutes = Math.round(minutes);
  return minutes > 0 ? minutes : null;
}

/**
 * 90 → "1h 30m", 60 → "1h", 45 → "45m", 0 → "0m".
 * @param minutes Duration in minutes.
 */
export function formatMinutes(minutes: number): string {
  const h = Math.floor(minutes / 60);
  const m = minutes % 60;
  return h && m ? `${h}h ${m}m` : h ? `${h}h` : `${m}m`;
}

/**
 * Monday of the week holding the date, as yyyy-mm-dd.
 * @param day A yyyy-mm-dd date.
 */
export function mondayOf(day: string): string {
  const d = new Date(`${day}T00:00:00`);
  d.setDate(d.getDate() - ((d.getDay() + 6) % 7));
  return isoDay(d);
}

/**
 * A local date as yyyy-mm-dd.
 * @param d The date.
 */
export function isoDay(d: Date): string {
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
}

/** Light time tracking API (week 5). */
@Injectable({ providedIn: 'root' })
export class TimeApi {
  /** HTTP client for API calls. */
  private readonly http = inject(HttpClient);

  /**
   * A ticket's entries and totals.
   * @param ticketId The ticket.
   */
  forTicket(ticketId: string): Promise<TicketTime> {
    return firstValueFrom(this.http.get<TicketTime>(`/api/tickets/${ticketId}/time`));
  }

  /**
   * Logs time.
   * @param ticketId The ticket.
   * @param body Minutes, day and note.
   */
  log(ticketId: string, body: { minutes: number; day: string; note: string | null }): Promise<void> {
    return firstValueFrom(this.http.post<void>(`/api/tickets/${ticketId}/time`, body));
  }

  /**
   * Changes an entry.
   * @param id The entry.
   * @param body Minutes, day and note.
   */
  edit(id: string, body: { minutes: number; day: string; note: string | null }): Promise<void> {
    return firstValueFrom(this.http.put<void>(`/api/time/${id}`, body));
  }

  /**
   * Deletes an entry.
   * @param id The entry.
   */
  remove(id: string): Promise<void> {
    return firstValueFrom(this.http.delete<void>(`/api/time/${id}`));
  }

  /** The running timer, or null. */
  async timer(): Promise<RunningTimer | null> {
    return (await firstValueFrom(this.http.get<RunningTimer | null>('/api/time/timer'))) ?? null;
  }

  /**
   * Starts the timer on a ticket (409 while another runs).
   * @param ticketId The ticket.
   */
  start(ticketId: string): Promise<void> {
    return firstValueFrom(this.http.post<void>(`/api/tickets/${ticketId}/timer`, {}));
  }

  /** Stops the timer and logs it. */
  stop(): Promise<{ id: string; minutes: number }> {
    return firstValueFrom(this.http.post<{ id: string; minutes: number }>('/api/time/timer/stop', {}));
  }

  /**
   * My entries for the 7 days from start.
   * @param start Monday, yyyy-mm-dd.
   */
  week(start: string): Promise<WeekEntry[]> {
    return firstValueFrom(this.http.get<WeekEntry[]>('/api/time/week', { params: { start } }));
  }
}
