import { describe, expect, it } from 'vitest';
import { lengthDays, loadPercent, rankBetween, sprintEnd } from './sprints.api';

describe('backlog planning helpers', () => {
  it('main: a 3-week sprint from Wed 6 Jan 2027 ends Tue 26 Jan; a drop lands between its neighbours; 21 of 24 points is 88%', () => {
    expect(sprintEnd('2027-01-06', 21)).toBe('2027-01-26');
    expect(lengthDays('2027-01-06', '2027-01-26')).toBe(21);
    expect(rankBetween(4, 6)).toBe(5);
    expect(loadPercent(21, 24)).toBe(88);
  });

  it('edge: no capacity before the first completed sprint; drops at the ends of a list or into an empty one', () => {
    expect(loadPercent(21, null)).toBeNull();
    expect(loadPercent(30, 24)).toBe(125);
    expect(rankBetween(undefined, 3)).toBe(2);
    expect(rankBetween(7, undefined)).toBe(8);
    expect(rankBetween(undefined, undefined)).toBe(1);
  });
});
