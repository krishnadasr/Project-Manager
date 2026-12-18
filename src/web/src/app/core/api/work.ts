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

/** The browser's local date as yyyy-mm-dd ("today" for due dates). */
export function localToday(now = new Date()): string {
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${now.getFullYear()}-${pad(now.getMonth() + 1)}-${pad(now.getDate())}`;
}

/** Cross-project reads for the signed-in user: My Day and the Pulse strip. */
@Injectable({ providedIn: 'root' })
export class WorkApi {
  private readonly http = inject(HttpClient);

  myDay(): Promise<MyDay> {
    return firstValueFrom(this.http.get<MyDay>('/api/my-day', { params: { today: localToday() } }));
  }

  pulse(): Promise<Pulse> {
    return firstValueFrom(this.http.get<Pulse>('/api/pulse', { params: { today: localToday() } }));
  }
}
