import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { localToday } from '../../core/api/work';
import { Standup, escalationLabel } from './standup';

describe('Standup', () => {
  it('shows updates, who has not posted and escalated blockers (main)', async () => {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(Standup);
    fixture.componentRef.setInput('id', 'p1');
    fixture.detectChanges();
    http.expectOne((r) => r.url === '/api/projects/p1/standup' && r.params.get('day') === localToday()).flush({
      day: localToday(),
      updates: [{ userId: 'u1', userName: 'Ann', done: 'PAY-1 Login', next: 'PAY-2', blockers: null, postedAt: '2026-12-21T12:00:00Z' }],
      missing: [{ userId: 'u2', name: 'Bo' }],
      blockers: [{ id: 't1', key: 'PAY-3', title: 'Keys', assignee: 'Bo', blockedReason: 'Waiting', blockedAt: null, escalationLevel: 2 }],
    });
    await new Promise((r) => setTimeout(r));
    fixture.detectChanges();
    const text = (fixture.nativeElement as HTMLElement).textContent!;
    expect(text).toContain('PAY-1 Login');
    expect(text).toContain('Not posted · 1');
    expect(text).toContain('Escalated L2');
  });

  it('shows no escalation badge below level 1 (edge)', () => {
    expect(escalationLabel(0)).toBeNull();
    expect(escalationLabel(undefined)).toBeNull();
    expect(escalationLabel(1)).toBe('Escalated L1');
  });
});
