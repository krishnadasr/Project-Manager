import { PersonRow } from './people.api';

/** One line of the org chart. */
export interface TreeRow {
  person: PersonRow;
  /** 0 = top. */
  depth: number;
  /** Direct reports. */
  reports: number;
  /** User ids above this person, nearest first. */
  above: string[];
}

/**
 * The reporting tree as indented lines, top people first. Someone whose manager is not in the list
 * (deactivated) becomes a top line; people in a loop, if one ever got in, are still listed once.
 * @param people Everyone.
 * @param closed User ids whose reports are folded away.
 */
export function orgTree(people: PersonRow[], closed: ReadonlySet<string> = new Set()): TreeRow[] {
  const ids = new Set(people.map((p) => p.userId));
  const below = new Map<string | null, PersonRow[]>();
  for (const p of people) {
    const key = p.reportsToUserId && ids.has(p.reportsToUserId) ? p.reportsToUserId : null;
    below.set(key, [...(below.get(key) ?? []), p]);
  }
  const rows: TreeRow[] = [];
  const seen = new Set<string>();
  const add = (p: PersonRow, above: string[], hidden: boolean) => {
    if (seen.has(p.userId)) return;
    seen.add(p.userId);
    const reports = below.get(p.userId) ?? [];
    if (!hidden) rows.push({ person: p, depth: above.length, reports: reports.length, above });
    for (const r of reports) add(r, [p.userId, ...above], hidden || closed.has(p.userId));
  };
  for (const p of below.get(null) ?? []) add(p, [], false);
  for (const p of people) add(p, [], false);
  return rows;
}

/**
 * True when a person may be put under a manager: not themself and nobody below them.
 * @param people Everyone.
 * @param userId The person who moves.
 * @param managerId The new manager.
 */
export function canReportTo(people: PersonRow[], userId: string, managerId: string): boolean {
  const target = orgTree(people).find((r) => r.person.userId === managerId);
  return userId !== managerId && !!target && !target.above.includes(userId);
}
