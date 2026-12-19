import { CustomField, fieldFilters, matchesFilter, missingRequired } from './custom-fields';

const env: CustomField = { id: 'f1', name: 'Environment', type: 'SingleSelect', required: true, appliesTo: ['Bug'], options: ['Staging', 'Production'] };
const tags: CustomField = { id: 'f2', name: 'Platforms', type: 'MultiSelect', required: false, appliesTo: [], options: ['iOS', 'Android'] };

describe('custom fields', () => {
  it('main: a required Bug field is missing on a bug, not on a task, and filters match single and multi values', () => {
    expect(missingRequired([env, tags], 'Bug', {})?.name).toBe('Environment');
    expect(missingRequired([env, tags], 'Task', {})).toBeNull();
    expect(fieldFilters([env, tags], []).map((f) => f.label)).toEqual(['Environment: Staging', 'Environment: Production', 'Platforms: iOS', 'Platforms: Android']);
    expect(matchesFilter({ f1: 'Production' }, 'f1|Production')).toBe(true);
    expect(matchesFilter({ f2: ['iOS', 'Android'] }, 'f2|Android')).toBe(true);
    expect(matchesFilter({ f1: 'Staging' }, 'f1|Production')).toBe(false);
  });

  it('edge: an empty list or unticked box counts as missing, and "No" matches a ticket without a value', () => {
    expect(missingRequired([{ ...env, appliesTo: [] }], 'Task', { f1: [] as unknown as string })?.id).toBe('f1');
    const box: CustomField = { id: 'f3', name: 'Signed off', type: 'Checkbox', required: false, appliesTo: [], options: [] };
    expect(fieldFilters([box], []).map((f) => f.value)).toEqual(['f3|true', 'f3|false']);
    expect(matchesFilter(null, 'f3|false')).toBe(true);
    expect(matchesFilter({ f3: true }, 'f3|false')).toBe(false);
  });
});
