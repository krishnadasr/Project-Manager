import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { DashboardScope, localToday } from '../../core/api/work';
import { WidgetPlace } from './widgets';

/** Metrics of the Deep dive; the first five measure days, the rest count tickets. */
export const METRICS = [
  { id: 'Cycle', label: 'Cycle time', days: true, dated: true, hint: 'First In progress to first Done or Verified' },
  { id: 'Lead', label: 'Lead time', days: true, dated: true, hint: 'Created to first Done or Verified' },
  { id: 'Coding', label: 'Coding time', days: true, dated: true, hint: 'First commit to pull request' },
  { id: 'Review', label: 'Review time', days: true, dated: true, hint: 'Pull request to merge' },
  { id: 'Qa', label: 'QA time', days: true, dated: true, hint: 'Merge to Verified' },
  { id: 'Done', label: 'Tickets done', days: false, dated: true, hint: 'Finished in the date range and still done' },
  { id: 'Open', label: 'Open tickets', days: false, dated: false, hint: 'Not done yet, today' },
  { id: 'Blocked', label: 'Blocked tickets', days: false, dated: false, hint: 'Blocked right now' },
  { id: 'Overdue', label: 'Overdue tickets', days: false, dated: false, hint: 'Open and past the due date' },
  { id: 'DueSoon', label: 'Due this week', days: false, dated: false, hint: 'Open and due in the next 7 days' },
] as const;
export type Metric = (typeof METRICS)[number]['id'];

export const GROUPS = [
  { id: 'Project', label: 'Project' },
  { id: 'Team', label: 'Team' },
  { id: 'Person', label: 'Person' },
  { id: 'Type', label: 'Ticket type' },
  { id: 'Label', label: 'Label' },
] as const;
export type Group = (typeof GROUPS)[number]['id'];

/** Whose work, and when; the query string of every insights call and of the Deep dive page. */
export interface InsightFilter {
  scope?: DashboardScope;
  projectId?: string;
  teamId?: string;
  from?: string;
  to?: string;
}

export interface CycleTrend {
  from: string;
  weeks: { week: string; count: number; median: number | null; p85: number | null }[];
  dots: { key: string; title: string; day: string; days: number }[];
  lead: { from: number; to: number | null; count: number }[];
  leadMedian: number | null;
  leadP85: number | null;
}

export interface UpcomingMilestone {
  id: string;
  projectId: string;
  projectName: string;
  name: string;
  targetDate: string | null;
  total: number;
  done: number;
  risk: 'NoDate' | 'OnTrack' | 'AtRisk' | 'Late';
  why: string;
}

export interface InsightRow {
  value: string;
  label: string;
  tickets: number;
  points: number;
  median: number | null;
  p85: number | null;
}

export interface InsightTicket {
  id: string;
  key: string;
  title: string;
  projectName: string;
  assignee: string;
  status: string;
  dueDate: string | null;
  doneDay: string | null;
  days: number | null;
  reason: string | null;
}

export interface FlowView {
  tickets: number;
  statuses: { status: string; days: number }[];
  days: { day: string; toDo: number; inProgress: number; done: number }[];
}

/**
 * Drops empty values, so the URL holds only what was picked.
 * @param p Query values.
 */
export function clean(p: object): Record<string, string> {
  return Object.fromEntries(Object.entries(p).filter(([, v]) => v !== undefined && v !== null && v !== '').map(([k, v]) => [k, String(v)]));
}

/** Insights and dashboard layout (FR-8.1, 8.3, 8.4, 8.5). */
@Injectable({ providedIn: 'root' })
export class InsightsApi {
  /** HTTP client for API calls. */
  private readonly http = inject(HttpClient);

  /**
   * Cycle-time trend and lead-time distribution, last 12 weeks.
   * @param f Whose work.
   */
  cycle(f: InsightFilter): Promise<CycleTrend> {
    return this.get('cycle', f);
  }

  /**
   * The next milestones with progress and risk.
   * @param f Whose work.
   */
  milestones(f: InsightFilter): Promise<UpcomingMilestone[]> {
    return this.get('milestones', f);
  }

  /**
   * Time in status and cumulative flow.
   * @param f Whose work, and when.
   */
  flow(f: InsightFilter): Promise<FlowView> {
    return this.get('flow', f);
  }

  /**
   * A metric per group.
   * @param metric The metric.
   * @param by The grouping.
   * @param f Whose work, and when.
   */
  table(metric: Metric, by: Group, f: InsightFilter): Promise<{ rows: InsightRow[]; total: InsightRow }> {
    return this.get('table', { ...f, metric, by });
  }

  /**
   * Download link of the same table.
   * @param metric The metric.
   * @param by The grouping.
   * @param f Whose work, and when.
   */
  csvUrl(metric: Metric, by: Group, f: InsightFilter): string {
    return `/api/insights/table.csv?${new HttpParams({ fromObject: clean({ ...f, metric, by, today: localToday() }) })}`;
  }

  /**
   * The tickets behind a number.
   * @param query Metric, filter, group value and day limits.
   * @param page Page number from 0.
   */
  tickets(query: object, page: number): Promise<{ total: number; items: InsightTicket[] }> {
    return this.get('tickets', { ...query, page });
  }

  /**
   * The user's own layout; null = the default.
   * @param scope Dashboard scope.
   */
  layout(scope: DashboardScope): Promise<WidgetPlace[] | null> {
    return firstValueFrom(this.http.get<{ widgets: WidgetPlace[] | null }>('/api/dashboard/layout', { params: { scope } })).then((r) => r.widgets);
  }

  /**
   * Saves the user's own layout.
   * @param scope Dashboard scope.
   * @param widgets Widgets in order; null = back to the default.
   */
  saveLayout(scope: DashboardScope, widgets: WidgetPlace[] | null): Promise<unknown> {
    const params = { scope };
    return firstValueFrom(widgets ? this.http.put('/api/dashboard/layout', { widgets }, { params }) : this.http.delete('/api/dashboard/layout', { params }));
  }

  /**
   * GET /api/insights/{path}.
   * @param path Endpoint.
   * @param query Query values.
   */
  private get<T>(path: string, query: object): Promise<T> {
    return firstValueFrom(this.http.get<T>(`/api/insights/${path}`, { params: clean({ ...query, today: localToday() }) }));
  }
}
