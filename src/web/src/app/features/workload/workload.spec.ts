import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { AssigneeSelect } from './assignee-select';
import { Load, loadTone } from './workload.api';

const load = (planned: number, available: number): Load => ({ planned, available, percent: available ? (planned / available) * 100 : planned ? null : 0, leaveDays: 0, noEstimate: 0, over: planned > available });

describe('workload', () => {
  it('colours a load: light under 80%, normal to exactly 100%, red above', () => {
    expect([load(25, 32), load(26, 32), load(32, 32), load(32.5, 32), load(0, 0), load(1, 0)].map(loadTone)).toEqual(['light', 'normal', 'normal', 'over', 'away', 'over']);
  });

  it('shows suggestions first with the reason, and warns about the current assignee without blocking', async () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const f = TestBed.createComponent(AssigneeSelect);
    f.componentRef.setInput('projectId', 'p');
    f.componentRef.setInput('ticket', 't');
    f.componentRef.setInput('people', [{ userId: 'a', name: 'Asha' }, { userId: 'r', name: 'Ravi' }]);
    f.componentRef.setInput('value', 'a');
    f.detectChanges();
    await new Promise((r) => setTimeout(r, 5));
    TestBed.inject(HttpTestingController).expectOne('/api/projects/p/assignees?ticketId=t').flush([
      { userId: 'r', name: 'Ravi', free: 12, after: load(20, 32), onLeave: false, warning: null, reason: '12 h free · skill: login' },
      { userId: 'a', name: 'Asha', free: 0, after: load(40, 32), onLeave: false, warning: '125% of 32 h in Sprint 4', reason: null },
    ]);
    await new Promise((r) => setTimeout(r));
    f.detectChanges();
    const el = f.nativeElement as HTMLElement;
    expect(el.querySelector('optgroup option')!.textContent).toContain('Ravi · 12 h free · skill: login');
    expect(el.querySelector('[role=status]')!.textContent).toContain('Asha: 125% of 32 h in Sprint 4');
    expect(el.querySelector('select')!.disabled).toBe(false);
    expect(el.querySelector('select')!.value).toBe('a');
  });
});
