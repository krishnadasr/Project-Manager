import { DashboardScope } from '../../core/api/work';

/** One widget on the grid: 1 to 3 columns wide. */
export interface WidgetPlace {
  id: WidgetId;
  width: number;
}

/** Every widget in default order; `only` / `not` limit it to some dashboard scopes. */
const CATALOG = [
  { id: 'projects', label: 'Projects', width: 3, only: ['Portfolio'] },
  { id: 'health', label: 'Project health', width: 1, only: ['Project'] },
  { id: 'sprint', label: 'Sprint progress', width: 2, only: ['Project'] },
  { id: 'burnup', label: 'Sprint burn-up', width: 3, only: ['Project'] },
  { id: 'capacity', label: 'Capacity, next 4 weeks', width: 3, not: ['Mine'] },
  { id: 'cycle-trend', label: 'Cycle time trend', width: 2 },
  { id: 'milestones', label: 'Upcoming milestones', width: 1 },
  { id: 'status', label: 'Status breakdown', width: 1 },
  { id: 'blockers', label: 'Blockers, oldest first', width: 1 },
  { id: 'due', label: 'Overdue and due soon', width: 1 },
  { id: 'lead-times', label: 'Lead time distribution', width: 2 },
  { id: 'blocker-ages', label: 'Blockers by age', width: 1 },
  { id: 'workload', label: 'Workload', width: 1 },
  { id: 'activity', label: 'Recent activity', width: 2 },
] as const satisfies readonly { id: string; label: string; width: number; only?: DashboardScope[]; not?: DashboardScope[] }[];

export type WidgetId = (typeof CATALOG)[number]['id'];

/** A widget of the library. */
export interface Widget {
  id: WidgetId;
  label: string;
  width: number;
}

/**
 * The widgets a scope can show, in default order.
 * @param scope Dashboard scope.
 */
export function widgetsOf(scope: DashboardScope): Widget[] {
  return CATALOG.filter((w) => ('only' in w ? (w.only as readonly string[]).includes(scope) : 'not' in w ? !(w.not as readonly string[]).includes(scope) : true)).map(({ id, label, width }) => ({ id, label, width }));
}

/**
 * The layout to draw: the saved one without widgets this scope no longer has, or the default.
 * A widget that ships later is offered in the library; it never moves a saved layout.
 * @param scope Dashboard scope.
 * @param saved The user's layout; null = default.
 */
export function layoutOf(scope: DashboardScope, saved: WidgetPlace[] | null | undefined): WidgetPlace[] {
  const known = widgetsOf(scope);
  return saved
    ? saved.filter((s) => known.some((w) => w.id === s.id)).map((s) => ({ id: s.id, width: Math.min(3, Math.max(1, s.width)) }))
    : known.map(({ id, width }) => ({ id, width }));
}
