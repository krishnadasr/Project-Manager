import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Readiness } from './qa-run';
import { RunProgress, passRateText } from './qa.api';
import { parts } from './qa';

const progress = (extra: Partial<RunProgress> = {}): RunProgress => ({ total: 20, notRun: 1, passed: 15, failed: 3, blocked: 0, skipped: 1, passRate: 78.9, ...extra });

describe('QA', () => {
  it('shows the readiness verdict, open bugs and the latest pass rate (main: 15/3/1/1 → 78.9%, Not ready)', async () => {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(Readiness);
    fixture.componentRef.setInput('id', 'p1');
    fixture.componentRef.setInput('milestoneId', 'm1');
    fixture.detectChanges();
    http.expectOne('/api/projects/p1/milestones/m1/readiness').flush({
      milestone: { id: 'm1', name: 'Release 1.0', type: 'Release', versionTag: 'v1.0', targetDate: null },
      openBugs: { Minor: 1, Major: 0, Critical: 0, Blocker: 0, None: 0 },
      latestRun: { id: 'r1', name: 'Regression', createdAt: '2027-01-15T10:00:00Z', progress: progress() },
      stories: 2,
      storiesNotVerified: 1,
      openPrs: 2,
      verdict: 'NotReady',
      thresholds: { notReadyBelow: 80, atRiskBelow: 95 },
    });
    await new Promise((r) => setTimeout(r));
    fixture.detectChanges();
    const text = (fixture.nativeElement as HTMLElement).textContent!;
    expect(text).toContain('Not ready');
    expect(text).toContain('78.9%');
    expect(text).toContain('15/19 passed');
    expect((fixture.nativeElement as HTMLElement).querySelector('[aria-label="Open pull requests"] .big')!.textContent!.trim()).toBe('2');
  });

  it('shows a dash when nothing counts toward the pass rate, and splits tag and step lists (edge)', () => {
    expect(passRateText(progress({ total: 1, passed: 0, failed: 0, skipped: 1, notRun: 0, passRate: null }))).toBe('—');
    expect(passRateText(progress({ passRate: 80 }))).toBe('80.0%');
    expect(parts(' smoke, ,login ')).toEqual(['smoke', 'login']);
    expect(parts('Open cart\n\nPay', /\n/)).toEqual(['Open cart', 'Pay']);
  });
});
