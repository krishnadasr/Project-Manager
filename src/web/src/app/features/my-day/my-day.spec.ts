import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { MyDay as Day, WorkItem, localToday } from '../../core/api/work';
import { MyDay } from './my-day';

const item = (key: string, extra: Partial<WorkItem> = {}): WorkItem => ({
  id: key, key, title: `Title ${key}`, type: 'Task', projectId: 'p1', projectName: 'Payments', status: 'In progress',
  priority: 'Medium', dueDate: null, points: 3, blockedReason: null, blockedAt: null, ...extra,
});

describe('MyDay', () => {
  const flush = () => new Promise((r) => setTimeout(r));

  async function render(day: Day) {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(MyDay);
    fixture.detectChanges();
    http.expectOne((r) => r.url === '/api/my-day' && r.params.get('today') === localToday()).flush(day);
    await flush();
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  it('shows blocked, due and open work in their sections; QA only for testers', async () => {
    const el = await render({
      blocked: [item('PAY-1', { blockedReason: 'Waiting for keys', blockedAt: new Date().toISOString() })],
      due: [item('PAY-2', { dueDate: localToday(), priority: 'High' })],
      inReview: [],
      readyForQa: [],
      open: [item('PAY-3')],
    });
    const sections = [...el.querySelectorAll('section[aria-label]')].map((s) => s.getAttribute('aria-label'));
    expect(sections).toEqual(['Blocked', 'Due today', 'In review', 'My open tickets']);
    expect(el.querySelector('[aria-label=Blocked]')!.textContent).toContain('Blocked today: Waiting for keys');
    expect(el.querySelector('[aria-label="Due today"]')!.textContent).toContain('Due today · 3 pts · High');
    expect(el.textContent).toContain('3 open');
  });

  it('shows the empty state when nothing is assigned', async () => {
    const el = await render({ blocked: [], due: [], inReview: [], readyForQa: [], open: [] });
    expect(el.textContent).toContain('Nothing assigned to you.');
    expect(el.querySelector('section[aria-label]')).toBeNull();
  });
});
