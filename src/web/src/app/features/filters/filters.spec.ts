import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { filterQuery, matches, parseFilter } from '../board/ticket-filter';
import { TicketRow } from '../tickets/tickets.api';
import { FilterPage } from './filter-page';
import { FilterOptions, FilterResult, FilterView, sentence } from './filters.api';

const settle = async (ms = 0) => { await new Promise((r) => setTimeout(r, ms)); TestBed.tick(); await new Promise((r) => setTimeout(r)); };

const PROJECT = { id: 'p1', key: 'MA', name: 'Mobile app' };
const OPTIONS = {
  projects: [{ ...PROJECT, canShare: true }], statuses: [{ id: 's1', name: 'To do', category: 'ToDo' }], people: [{ userId: 'u1', name: 'Asha K' }],
  labels: ['ios'], sprints: [], milestones: [], fields: [],
} as unknown as FilterOptions;
const view = (mine: boolean): FilterView => ({ id: 'v1', name: 'Launch bugs', kind: 'filter', query: 'type=Bug&sprint=all', shared: false, mine, owner: 'Asha K', people: mine ? [] : null, projects: [PROJECT] });
const result = (v: FilterView | null, total = 1): FilterResult => ({
  view: v, total, categories: [{ category: 'ToDo', count: total }],
  tickets: [{ id: 't1', key: 'MA-1', title: 'Crash on login', type: 'Bug', status: 'To do', category: 'ToDo', assignee: null, priority: 'High', labels: ['ios'], dueDate: null, blocked: false }],
});

async function open(id: string) {
  TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
  TestBed.inject(AuthService).me.set({ userId: 'u9', name: 'Me', email: 'me@x.dev', orgId: 'o', orgName: 'Acme', orgRole: 'Member', permissions: [] });
  const http = TestBed.inject(HttpTestingController);
  const fixture = TestBed.createComponent(FilterPage);
  fixture.componentRef.setInput('id', id);
  fixture.autoDetectChanges();
  http.expectOne((r) => r.url.startsWith('/api/projects')).flush([PROJECT]);
  return { http, el: fixture.nativeElement as HTMLElement };
}

describe('Filters', () => {
  afterEach(() => document.querySelectorAll('.cdk-overlay-container').forEach((x) => x.remove()));

  it('board: a status category and the active sprint of a saved filter match; other URL keys stay', () => {
    const t = { id: 't1', statusId: 's2', sprintId: 'x', labels: [], title: '', key: 'MA-1' } as unknown as TicketRow;
    const context = { me: undefined, activeSprint: 'x', openPr: new Set<string>(), categories: new Map([['s2', 'InProgress']]) };
    expect(matches(t, parseFilter('status=InProgress&sprint=active'), context)).toBe(true);
    expect(matches(t, parseFilter('status=Done&sprint=active'), context)).toBe(false);
    expect(matches({ ...t, sprintId: null }, parseFilter('sprint=active'), { ...context, activeSprint: undefined })).toBe(false);
    expect(filterQuery(parseFilter('label=ios&label=web'), 'view=list&label=old')).toBe('view=list&label=ios&label=web');
  });

  it('reads as a sentence, also when something in it was removed', () => {
    const text = sentence(parseFilter('type=Bug&assignee=u1&assignee=gone&status=Done&sprint=all'), ['Mobile app'], OPTIONS).map((p) => p.text).join('');
    expect(text).toBe('Show bugs in Mobile app assigned to Asha K or something removed that are done');
  });

  it('a link you may not open shows nothing of the filter', async () => {
    const { http, el } = await open('v1');
    http.expectOne('/api/views/v1/tickets').flush({ title: 'Not found' }, { status: 404, statusText: 'Not Found' });
    await settle();
    expect(el.textContent).toContain('This filter isn’t available');
    expect(el.querySelector('table, app-filter-sentence')).toBeNull();
  });

  it('a filter shared with you shows its tickets, and offers a copy but no edit', async () => {
    const { http, el } = await open('v1');
    http.expectOne('/api/views/v1/tickets').flush(result(view(false)));
    await settle();
    expect(el.textContent).toContain('Crash on login');
    expect(el.textContent).toContain('From Asha K');
    expect(el.textContent).toContain('Save my own copy');
    expect(el.querySelector('[aria-label="Delete filter"]')).toBeNull();
    await settle(300);
    http.expectNone((r) => r.url.startsWith('/api/views/preview')); // the result came with the filter
  });

  it('new: previews, then saves for picked people with the link', async () => {
    const { http, el } = await open('new');
    await settle(300);
    http.match((r) => r.url.startsWith('/api/views/options')).forEach((r) => r.flush(OPTIONS));
    http.expectOne('/api/views/preview?project=p1&sprint=all').flush(result(null, 7));
    await settle();
    expect(el.querySelector('.count')?.textContent).toContain('7');

    [...el.querySelectorAll('button')].find((b) => b.textContent!.includes('Save and share'))!.click();
    await settle();
    const dialog = document.querySelector('app-share-dialog')!;
    const name = dialog.querySelector<HTMLInputElement>('input[maxlength="80"]')!;
    name.value = ' Launch ';
    name.dispatchEvent(new Event('input'));
    dialog.querySelectorAll<HTMLInputElement>('input[type=radio]')[2].click();
    http.expectOne('/api/views/people?project=p1').flush([{ userId: 'u1', name: 'Asha K' }]);
    await settle();
    dialog.querySelector<HTMLInputElement>('.list input')!.click();
    await settle();
    dialog.querySelector('form')!.dispatchEvent(new Event('submit'));
    expect(http.expectOne('/api/projects/p1/views').request.body).toEqual({ name: 'Launch', kind: 'filter', query: 'sprint=all', projectIds: ['p1'], shared: false, people: ['u1'] });
  });
});
