import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Milestone } from './milestones.api';
import { Milestones, milestoneTone, percentDone } from './milestones';

const ms = (extra: Partial<Milestone> = {}): Milestone => ({
  id: 'm1', name: 'Beta', description: null, targetDate: '2026-12-31', status: 'Active', savedStatus: 'Active', type: 'Release', versionTag: 'v0.1',
  progress: { total: 4, done: 3, totalPoints: 10, donePoints: 8, overdue: 1, openBugs: 2 }, testsPassed: null, ...extra,
});

describe('Milestones', () => {
  it('lists milestones with progress, overdue, open bugs and tests passed (main)', async () => {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(Milestones);
    fixture.componentRef.setInput('id', 'p1');
    fixture.detectChanges();
    http.expectOne((r) => r.url.endsWith('/projects/p1')).flush({ id: 'p1', name: 'Payments', permissions: [] });
    http.expectOne((r) => r.url === '/api/projects/p1/milestones').flush([ms()]);
    await new Promise((r) => setTimeout(r));
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.textContent).toContain('Release v0.1');
    expect(el.textContent).toContain('3/4 tickets');
    expect(el.textContent).toContain('1 overdue');
    // Canvas Releases table: open bugs and tests passed are columns.
    expect(el.querySelector('td[data-label="Open bugs"]')!.textContent!.trim()).toBe('2');
    expect(el.querySelector('td[data-label="Tests passed"]')!.textContent!.trim()).toBe('not run');
    expect(el.querySelector('[role=progressbar]')!.getAttribute('aria-valuenow')).toBe('75');
    expect(el.textContent).not.toContain('Edit');
  });

  it('missed shows as blocked; no tickets is 0 % (edge)', () => {
    expect(milestoneTone('Missed')).toBe('block');
    expect(percentDone(ms({ progress: { total: 0, done: 0, totalPoints: 0, donePoints: 0, overdue: 0, openBugs: 0 } }))).toBe(0);
  });
});
