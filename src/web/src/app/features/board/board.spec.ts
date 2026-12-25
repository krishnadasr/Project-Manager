import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { Project } from '../projects/projects.api';
import { TicketRow, TicketsApi } from '../tickets/tickets.api';
import { ProjectBoard, rankBetween } from './project-board';
import { iso } from './ticket-calendar';
import { matches, readFilter } from './ticket-filter';
import { convertToParamMap } from '@angular/router';

const project = (permissions: string[]) =>
  ({
    id: 'p1', key: 'MA', name: 'Mobile app', archivedAt: null, permissions,
    statuses: [
      { id: 's1', name: 'To do', category: 'ToDo', position: 0, wipLimit: null },
      { id: 's2', name: 'In progress', category: 'InProgress', position: 1, wipLimit: 1 },
    ],
  }) as unknown as Project;

const row = (id: string, statusId: string, rank: number): TicketRow => ({
  id, key: `MA-${rank}`, type: 'Task', title: `Ticket ${id}`, statusId, rank, assigneeUserId: 'u1', priority: 'Medium',
  points: 2, hours: null, labels: [], dueDate: null, parentId: null, sprintId: null,
});

describe('Board', () => {
  afterEach(() => vi.restoreAllMocks());
  const flush = () => new Promise((r) => setTimeout(r));

  async function render(permissions: string[], lanes?: 'assignee', phone = false) {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    TestBed.inject(AuthService).me.set({ userId: 'u9', name: 'Me', email: 'me@x.dev', orgId: 'o', orgName: 'Acme', orgRole: 'Member', permissions: [] });
    const http = TestBed.inject(HttpTestingController);
    if (phone) vi.spyOn(window, 'matchMedia').mockReturnValue({ matches: true, addEventListener: () => undefined, removeEventListener: () => undefined } as unknown as MediaQueryList);
    const fixture = TestBed.createComponent(ProjectBoard);
    fixture.componentRef.setInput('id', 'p1');
    // Like the router (withComponentInputBinding): an absent query param is set to undefined.
    fixture.componentRef.setInput('view', undefined);
    fixture.componentRef.setInput('lanes', lanes);
    fixture.detectChanges();
    await flush();
    http.expectOne('/api/projects/p1').flush(project(permissions));
    http.expectOne('/api/projects/p1/tickets').flush([row('a', 's1', 1), row('b', 's1', 2), { ...row('c', 's2', 3), assigneeUserId: null }, row('d', 's2', 4)]);
    http.expectOne('/api/projects/p1/members').flush([{ id: 'm1', userId: 'u1', name: 'Asha K', email: 'a@x.dev', role: 'Developer', pending: false }]);
    http.expectOne('/api/projects/p1/sprints').flush([]);
    await flush();
    http.expectOne('/api/projects/p1/fields').flush({ limit: 3, fields: [] });
    await flush();
    fixture.detectChanges();
    return { fixture, board: fixture.componentInstance, el: fixture.nativeElement as HTMLElement, http };
  }

  it('moves a card at once and saves status + rank', async () => {
    const { fixture, board, el, http } = await render(['project.view', 'ticket.transition.any']);
    expect(el.textContent).toContain('In progress · 2');

    const move = board.move(row('a', 's1', 1), 's2', rankBetween(3, undefined));
    fixture.detectChanges();
    expect(el.textContent).toContain('In progress · 3');
    expect(el.querySelector('.over')?.textContent).toContain('WIP limit 1'); // over the limit shows

    const req = http.expectOne('/api/tickets/a');
    expect(req.request.method).toBe('PATCH');
    expect(req.request.body).toEqual({ statusId: 's2', rank: 4 });
    req.flush(null, { status: 204, statusText: 'No Content' });
    await move;
  });

  it('gives a Viewer no move controls, and a refused move snaps back', async () => {
    const { fixture, board, el, http } = await render(['project.view']);
    expect(el.querySelector('[aria-label^="Move "]')).toBeNull();
    expect(el.querySelectorAll('.tcard.cdk-drag-disabled').length).toBe(4);

    const move = board.move(row('a', 's1', 1), 's2', 4);
    http.expectOne('/api/tickets/a').flush({ title: 'Forbidden' }, { status: 403, statusText: 'Forbidden' });
    await move;
    fixture.detectChanges();
    expect(el.textContent).toContain('In progress · 2');
  });

  it('Week 11: swimlanes by assignee, collapsible, red header over the WIP limit (main)', async () => {
    const { fixture, el } = await render(['project.view'], 'assignee');
    const heads = [...el.querySelectorAll('.lane-head')].map((h) => h.textContent!.trim());
    expect(heads[0]).toContain('Asha K');
    expect(heads[1]).toContain('Unassigned'); // the no-assignee lane comes last
    expect(el.querySelector('.over-limit')).not.toBeNull(); // In progress holds 2 > limit 1 across lanes
    (el.querySelector('.lane-head') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(el.querySelector('.lane-head')!.getAttribute('aria-expanded')).toBe('false');
  });

  it('opens as a board without swimlanes when the URL has no view or lanes', async () => {
    const { fixture, el } = await render(['project.view']);
    expect(el.querySelector('.views [aria-selected="true"]')?.textContent).toContain('Board');
    expect(el.querySelector('.lane-head')).toBeNull();
    (el.querySelector('.more-btn') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect((el.querySelector('[aria-label="Swimlanes"]') as HTMLSelectElement | null)?.value).toBe('none');
  });

  it('keeps extra filters behind the Filters button, counts the ones that are on and clears them together', async () => {
    const { fixture, el } = await render(['project.view']);
    const settle = async () => { await flush(); fixture.detectChanges(); };
    const button = el.querySelector('.more-btn') as HTMLButtonElement;
    expect(el.querySelector('#more-filters')).toBeNull();
    await TestBed.inject(Router).navigate([], { queryParams: { priority: 'High', blocked: '1', assignee: 'u1' } });
    await settle();
    expect(button.querySelector('.n')?.textContent).toBe('2'); // Assignee has its own box and is not counted
    button.click();
    fixture.detectChanges();
    expect(button.getAttribute('aria-expanded')).toBe('true');
    expect((el.querySelector('[aria-label="Priority"]') as HTMLSelectElement).value).toBe('High');
    ([...el.querySelectorAll('#more-filters button')].find((b) => b.textContent!.includes('Clear')) as HTMLButtonElement).click();
    await settle();
    expect(TestBed.inject(Router).url).toBe('/?assignee=u1');
    expect(button.querySelector('.n')).toBeNull();
    expect((el.querySelector('[aria-label="Priority"]') as HTMLSelectElement).value).toBe('');
  });

  it('tells the top bar which project and sprint are on screen, until the board closes', async () => {
    const { fixture } = await render(['project.view']);
    const api = TestBed.inject(TicketsApi);
    expect(api.board()).toEqual({ projectId: 'p1', sprintId: undefined });
    fixture.destroy();
    expect(api.board()).toBeNull();
  });

  it.each([undefined, 'assignee'] as const)('phone: a column chip scrolls every lane to that column (lanes: %s)', async (lanes) => {
    const { el } = await render(['project.view'], lanes, true);
    const boards = [...el.querySelectorAll<HTMLElement>('.board')];
    expect(boards.length).toBe(lanes ? 2 : 1);
    const ids = [...el.querySelectorAll('.column')].map((c) => c.id);
    expect(new Set(ids).size).toBe(ids.length);
    const scrolls = boards.map((b) => {
      Object.defineProperty(b.children[0], 'offsetLeft', { value: 16 });
      Object.defineProperty(b.children[1], 'offsetLeft', { value: 386 });
      return (b.scrollTo = vi.fn());
    });
    ([...el.querySelectorAll('.col-tabs button')].find((b) => b.textContent!.includes('In progress')) as HTMLButtonElement).click();
    for (const s of scrolls) expect(s).toHaveBeenCalledWith(expect.objectContaining({ left: 370 }));
  });

  it('Week 11: the URL filter defaults to the active sprint and reads "me" (edge)', () => {
    const t = { ...row('a', 's1', 1), sprintId: 'old' } as TicketRow;
    const ctx = { me: 'u1', activeSprint: 'now', openPr: new Set<string>() };
    expect(matches(t, readFilter(convertToParamMap({})), ctx)).toBe(false); // not in the active sprint
    expect(matches(t, readFilter(convertToParamMap({ sprint: 'all', assignee: 'me' })), ctx)).toBe(true);
    expect(matches(t, readFilter(convertToParamMap({ sprint: 'all', pr: '1' })), ctx)).toBe(false);
    expect(iso(new Date(2027, 0, 5))).toBe('2027-01-05');
  });

  it('Week 12: several values of one filter mean any of them, and old single-value links still work', () => {
    const ctx = { me: 'u1', activeSprint: undefined, openPr: new Set<string>() };
    const rows = [row('a', 's1', 1), row('b', 's2', 2), row('c', 's3', 3)] as TicketRow[];
    const shown = (q: Record<string, string | string[]>) => rows.filter((t) => matches(t, readFilter(convertToParamMap({ sprint: 'all', ...q })), ctx)).map((t) => t.statusId);
    expect(shown({ status: ['s1', 's3'] })).toEqual(['s1', 's3']);
    expect(shown({ status: 's2' })).toEqual(['s2']);
  });

  it('ranks between neighbours', () => {
    expect([rankBetween(), rankBetween(undefined, 2), rankBetween(2), rankBetween(1, 2)]).toEqual([1, 1, 3, 1.5]);
  });
});
