import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { DayItem, MyDay as Day, localToday } from '../../core/api/work';
import { MyDay, itemMeta } from './my-day';

const item = (id: string, extra: Partial<DayItem> = {}): DayItem => ({
  kind: 'Ticket', id, ticketId: id, key: id, title: `Title ${id}`, projectName: 'Payments', status: 'In progress',
  priority: 'Medium', dueDate: null, points: 3, blockedReason: null, blockedAt: null, text: null, doneStatusId: 'done',
  bucket: 'Later', pinned: false, order: null, ...extra,
});

const day = (items: DayItem[]): Day => ({ blocked: [], due: [], inReview: [], readyForQa: [], open: [], items, weekStart: '2026-12-14' });

describe('MyDay', () => {
  const flush = () => new Promise((r) => setTimeout(r));

  async function render(d: Day) {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(MyDay);
    fixture.detectChanges();
    http.expectOne((r) => r.url === '/api/my-day' && r.params.get('today') === localToday()).flush(d);
    await flush();
    fixture.detectChanges();
    return { el: fixture.nativeElement as HTMLElement, http, fixture };
  }

  it('groups ranked items into Today, This week and Later', async () => {
    const { el } = await render(day([
      item('PAY-1', { bucket: 'Today', blockedReason: 'Waiting for keys', blockedAt: new Date().toISOString() }),
      item('todo-1', { kind: 'Todo', key: null, ticketId: null, title: 'Call bank', bucket: 'Today', pinned: true, order: 1 }),
      item('PAY-2', { bucket: 'ThisWeek', priority: 'High' }),
      item('PAY-3'),
    ]));
    const titles = [...el.querySelectorAll('section[aria-label]')].map((s) => s.getAttribute('aria-label'));
    expect(titles).toEqual(['Today', 'This week', 'Later']);
    expect(el.querySelector('[aria-label=Today]')!.textContent).toContain('Blocked today: Waiting for keys');
    expect(el.querySelector('[aria-label=Today]')!.textContent).toContain('Call bank');
    expect(el.querySelector('[aria-label="This week"]')!.textContent).toContain('3 pts · High');
    expect(el.querySelector('[aria-label="Unpin Call bank"]')!.getAttribute('aria-pressed')).toBe('true');
    expect(el.textContent).toContain('4 items');
  });

  it('moves an item to another bucket and saves it for this week', async () => {
    const { el, http, fixture } = await render(day([item('PAY-3')]));
    (el.querySelector('.acts .move') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(el.querySelector('[aria-label=Today]')!.textContent).toContain('PAY-3');
    const put = http.expectOne((r) => r.url === '/api/my-day/items/PAY-3');
    expect(put.request.method).toBe('PUT');
    expect(put.request.body).toEqual({ bucket: 'Today' });
  });

  it('deletes a private to-do from its menu; a ticket has no Delete', async () => {
    const { el, http, fixture } = await render(day([item('PAY-3'), item('todo-1', { kind: 'Todo', key: null, ticketId: null, title: 'Call bank' })]));
    const entries = (title: string) => {
      (el.querySelector(`[aria-label="Actions for ${title}"]`) as HTMLButtonElement).click();
      fixture.detectChanges();
      return [...document.querySelectorAll<HTMLButtonElement>('.cdk-overlay-container .menu-item')];
    };
    expect(entries('Title PAY-3').map((b) => b.textContent!.trim())).not.toContain('Delete');
    entries('Title PAY-3'); // closes it again
    entries('Call bank').find((b) => b.textContent!.trim() === 'Delete')!.click();
    expect(http.expectOne('/api/todos/todo-1').request.method).toBe('DELETE');
  });

  it('shows the empty state when nothing is on the list', async () => {
    const { el } = await render(day([]));
    expect(el.textContent).toContain('Nothing on your plate.');
    expect(el.querySelector('section[aria-label]')).toBeNull();
  });

  it('meta line: late, due today, mention text', () => {
    const today = '2026-12-19';
    expect(itemMeta(item('A', { dueDate: '2026-12-17', points: null }), today)).toBe('2 d late');
    expect(itemMeta(item('A', { dueDate: today, points: null, priority: 'Urgent' }), today)).toBe('Due today · Urgent');
    expect(itemMeta(item('A', { kind: 'Mention', points: null, priority: 'Urgent', text: 'Ann: look' }), today)).toBe('Ann: look');
  });
});
