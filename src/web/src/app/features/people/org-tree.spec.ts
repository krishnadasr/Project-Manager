import { canReportTo, orgTree } from './org-tree';
import { PersonRow } from './people.api';

const person = (userId: string, reportsToUserId: string | null = null) => ({ userId, name: userId, reportsToUserId }) as PersonRow;
const people = [person('dev', 'lead'), person('cto'), person('lead', 'cto'), person('qa', 'gone')];

describe('orgTree', () => {
  it('lists managers above their reports, with the depth and what is folded away', () => {
    expect(orgTree(people).map((r) => [r.person.userId, r.depth, r.reports])).toEqual([['cto', 0, 1], ['lead', 1, 1], ['dev', 2, 0], ['qa', 0, 0]]);
    expect(orgTree(people, new Set(['cto'])).map((r) => r.person.userId)).toEqual(['cto', 'qa']);
  });

  it('refuses a move that would make a loop', () => {
    expect(canReportTo(people, 'cto', 'dev')).toBe(false);
    expect(canReportTo(people, 'cto', 'cto')).toBe(false);
    expect(canReportTo(people, 'dev', 'cto')).toBe(true);
    // A loop that is already there still shows everyone once.
    expect(orgTree([person('a', 'b'), person('b', 'a')]).map((r) => r.person.userId)).toEqual(['a', 'b']);
  });
});
