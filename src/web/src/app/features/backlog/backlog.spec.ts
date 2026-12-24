import { CdkDrag } from '@angular/cdk/drag-drop';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { provideRouter } from '@angular/router';
import { describe, expect, it } from 'vitest';
import { Backlog } from './backlog';
import { Backlog as BacklogData, BacklogTicket, lengthDays, loadPercent, rankBetween, sprintEnd } from './sprints.api';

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

describe('backlog drag and drop', () => {
  const ticket = (id: string): BacklogTicket => ({
    id, key: id, type: 'Task', title: `Title ${id}`, statusId: 'todo', statusName: 'To do', done: false, assigneeUserId: null,
    assigneeName: null, points: 3, hours: null, offScale: false, rank: 1, blocked: false,
  });

  /** Renders a planned sprint (PAY-1) and a backlog (PAY-2); returns each row's drag directive. */
  async function rows(canPlan: boolean): Promise<CdkDrag<BacklogTicket>[]> {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(Backlog);
    fixture.componentRef.setInput('id', 'p1');
    fixture.detectChanges();
    const data: BacklogData = {
      estimates: 'PointsOnly', pointScale: 'Fibonacci', lengthDays: 14, carryOver: 'Ask', capacity: null, canPlan, backlog: [ticket('PAY-2')],
      sprints: [{
        id: 's1', number: 1, name: 'Sprint 1', goal: null, startDate: '2027-01-04', endDate: '2027-01-17', status: 'Planned',
        workingDays: 10, points: 3, hours: 0, donePoints: 0, load: [], tickets: [ticket('PAY-1')],
      }],
    };
    http.expectOne('/api/projects/p1/backlog').flush(data);
    http.expectOne('/api/projects/p1/sprints/active').flush(null);
    http.expectOne((r) => r.url.endsWith('/projects/p1')).flush({ id: 'p1', name: 'Payments', permissions: [] });
    await new Promise((r) => setTimeout(r));
    fixture.detectChanges();
    return fixture.debugElement.queryAll(By.directive(CdkDrag)).map((d) => d.injector.get(CdkDrag));
  }

  it('main: every row belongs to the list it is shown in, so a drop reaches that list', async () => {
    const drags = await rows(true);
    expect(drags.map((d) => [d.data.key, d.dropContainer?.data])).toEqual([['PAY-1', 's1'], ['PAY-2', null]]);
    expect(drags.map((d) => d.disabled)).toEqual([false, false]);
  });

  it('edge: rows cannot be dragged by someone who cannot plan', async () => {
    expect((await rows(false)).map((d) => d.disabled)).toEqual([true, true]);
  });
});
