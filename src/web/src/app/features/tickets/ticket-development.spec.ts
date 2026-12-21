import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Development } from '../projects/git.api';
import { TicketDevelopment, span } from './ticket-development';

const dev = (extra: Partial<Development> = {}): Development => ({
  branches: [{ name: 'feature/PRJ-12-login', deleted: false, repo: 'acme/app', url: 'https://github.com/acme/app/tree/feature%2FPRJ-12-login' }],
  pullRequests: [
    { number: 7, title: 'PRJ-12: login', state: 'open', draft: false, review: 'approved', author: 'dev', url: 'https://github.com/acme/app/pull/7', mergedAt: null, repo: 'acme/app', build: 'failed' },
  ],
  commits: [{ sha: 'abc1234', message: 'PRJ-12 wip', author: 'dev', at: '2026-12-20T10:00:00Z', url: 'https://github.com/acme/app/commit/abc1234' }],
  build: 'failed',
  cycle: { firstCommitAt: '2026-12-18T10:00:00Z', prOpenedAt: '2026-12-20T14:30:00Z', prMergedAt: null, verifiedAt: null },
  ...extra,
});

describe('TicketDevelopment', () => {
  async function render(data: Development) {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const fixture = TestBed.createComponent(TicketDevelopment);
    fixture.componentRef.setInput('ticketId', 't1');
    fixture.componentRef.setInput('ticketKey', 'PRJ-12');
    fixture.detectChanges();
    TestBed.inject(HttpTestingController).expectOne('/api/tickets/t1/development').flush(data);
    await new Promise((r) => setTimeout(r));
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  it('shows PRs with review and build, the branch, commits and Coding → Review → QA times (main)', async () => {
    const el = await render(dev());
    const text = el.textContent!;
    expect(text).toContain('#7 PRJ-12: login');
    expect(text).toContain('Approved');
    expect(text).toContain('Build failed');
    expect(text).toContain('feature/PRJ-12-login');
    expect(text).toContain('abc1234');
    const cycle = [...el.querySelectorAll('[aria-label="Cycle time"] b')].map((b) => b.textContent);
    expect(cycle).toEqual(['2d 4h', 'in progress', '–']);
    expect(el.querySelector<HTMLAnchorElement>('a[href$="/pull/7"]')!.target).toBe('_blank');
  });

  it('shows how to link work when nothing is linked yet (edge)', async () => {
    const el = await render(dev({ branches: [], pullRequests: [], commits: [], build: null }));
    expect(el.textContent).toContain('Put PRJ-12 in a branch name');
    expect(el.querySelector('[aria-label="Cycle time"]')).toBeNull();
  });

  it('formats spans', () => {
    expect(span(null, null)).toBeNull();
    expect(span('2026-12-20T10:00:00Z', '2026-12-20T10:12:00Z')).toBe('12m');
    expect(span('2026-12-20T10:00:00Z', '2026-12-20T15:30:00Z')).toBe('5h 30m');
  });
});
