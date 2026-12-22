import { DialogRef } from '@angular/cdk/dialog';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { SearchResult } from './search.api';
import { SearchPalette } from './search-palette';

describe('Search palette', () => {
  const wait = (ms: number) => new Promise((r) => setTimeout(r, ms));

  function render() {
    const close = vi.fn();
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting(), { provide: DialogRef, useValue: { close } }],
    });
    const fixture = TestBed.createComponent(SearchPalette);
    fixture.detectChanges();
    const p = fixture.componentInstance as unknown as { type(v: string): void; key(e: KeyboardEvent): void };
    const typeAndSettle = async (v: string) => {
      p.type(v);
      fixture.detectChanges();
      await wait(250); // past the 200 ms debounce
      fixture.detectChanges();
    };
    return { fixture, p, close, typeAndSettle, http: TestBed.inject(HttpTestingController), el: fixture.nativeElement as HTMLElement };
  }

  const result: SearchResult = {
    query: 'login',
    groups: [
      { kind: 'ticket', hits: [{ kind: 'ticket', id: 't1', title: 'PRJ-12 Login fails', detail: 'In progress', projectId: 'p1', ref: 'PRJ-12', score: 10, at: '2026-12-20' }] },
      { kind: 'project', hits: [{ kind: 'project', id: 'p1', title: 'Login revamp', detail: 'PRJ', projectId: 'p1', ref: 'PRJ', score: 1, at: '2026-12-01' }] },
    ],
  } as SearchResult;

  it('shows grouped results and Enter opens the first one (main)', async () => {
    const { p, http, el, close, fixture, typeAndSettle } = render();
    const go = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    await typeAndSettle('login');
    http.expectOne((r) => r.url === '/api/search' && r.params.get('q') === 'login').flush(result);
    fixture.detectChanges();
    expect(el.textContent).toContain('Tickets');
    expect(el.textContent).toContain('PRJ-12 Login fails');
    expect(el.textContent).toContain('See all results');
    p.key(new KeyboardEvent('keydown', { key: 'Enter' }));
    expect(close).toHaveBeenCalled();
    expect(go).toHaveBeenCalledWith('/app/tickets/PRJ-12');
  });

  it('cancels the request of an older query (edge)', async () => {
    const { http, el, fixture, typeAndSettle } = render();
    await typeAndSettle('log');
    const stale = http.expectOne((r) => r.params.get('q') === 'log');
    await typeAndSettle('login');
    expect(stale.cancelled).toBe(true);
    http.expectOne((r) => r.params.get('q') === 'login').flush(result);
    fixture.detectChanges();
    expect(el.textContent).toContain('PRJ-12 Login fails');
  });
});
