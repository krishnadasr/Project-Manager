import { formatMinutes, mondayOf, parseDuration } from './time.api';

describe('time durations', () => {
  it('main: "1h 30m" and its other spellings are 90 minutes, shown as 1h 30m', () => {
    expect(['1h 30m', '1h30m', '1.5h', '1:30', '1.5', '90m'].map(parseDuration)).toEqual([90, 90, 90, 90, 90, 90]);
    expect([90, 60, 45].map(formatMinutes)).toEqual(['1h 30m', '1h', '45m']);
    expect(mondayOf('2026-12-19')).toBe('2026-12-14');
  });

  it('edge: empty, zero and nonsense are refused', () => {
    expect(['', '0', '0h 0m', 'soon', '1:75', 'h'].map(parseDuration)).toEqual([null, null, null, null, null, null]);
    expect(parseDuration('abc')).toBeNull();
    expect(parseDuration('25h')).toBe(1500); // read, then refused by the server (24 h max, TimeBacklogTests)
  });
});
