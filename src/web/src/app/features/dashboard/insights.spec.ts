import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Customize } from './customize';
import { CycleTrendChart, LeadTimes } from './cycle-trend';
import { CycleTrend, clean } from './insights.api';
import { WidgetPlace, layoutOf, widgetsOf } from './widgets';

const TREND: CycleTrend = {
  from: '2026-10-05',
  weeks: Array.from({ length: 12 }, (_, i) => ({ week: new Date(Date.parse('2026-10-05') + i * 7 * 86_400_000).toISOString().slice(0, 10), count: i === 11 ? 7 : 0, median: i === 11 ? 3 : null, p85: i === 11 ? 8 : null })),
  dots: [{ key: 'DP-1', title: 'One', day: '2026-12-21', days: 13 }],
  lead: [{ from: 0, to: 1, count: 2 }, { from: 21, to: null, count: 1 }],
  leadMedian: 3.5,
  leadP85: 9,
};

describe('Insights widgets', () => {
  beforeEach(() => TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] }));

  it('shows the weekly numbers in a table that links to the same tickets (main)', () => {
    const f = TestBed.createComponent(CycleTrendChart);
    f.componentRef.setInput('data', TREND);
    f.componentRef.setInput('filter', { projectId: 'p1' });
    f.detectChanges();
    const el = f.nativeElement as HTMLElement;
    const row = [...el.querySelectorAll('tbody tr')].at(-1)!;
    expect([...row.querySelectorAll('td')].map((c) => c.textContent!.trim())).toEqual(['21 Dec', '7', '3', '8']);
    expect(row.querySelector('a')!.getAttribute('href')).toBe('/app/dashboard/deep-dive?projectId=p1&metric=Cycle&from=2026-12-21&to=2026-12-27&list=1');
    const opened: string[] = [];
    f.componentInstance.open.subscribe((k) => opened.push(k));
    el.querySelector('.plot .dot')!.dispatchEvent(new Event('click'));
    expect(opened).toEqual(['DP-1']);
  });

  it('gives every lead-time column a name and its own limits (edge: no upper limit)', () => {
    const f = TestBed.createComponent(LeadTimes);
    f.componentRef.setInput('data', TREND);
    f.detectChanges();
    const links = [...(f.nativeElement as HTMLElement).querySelectorAll('a')];
    expect(links.map((a) => a.textContent!.replace(/\s+/g, ' ').trim())).toEqual(['2 tickets in 0–1 days', '1 ticket in > 21 days']);
    expect(links[1].getAttribute('href')).toContain('over=21');
    expect(links[1].getAttribute('href')).not.toContain('upTo');
  });

  it('keeps a saved layout, without widgets the scope does not have (edge)', () => {
    const saved: WidgetPlace[] = [{ id: 'activity', width: 3 }, { id: 'projects', width: 3 }, { id: 'status', width: 1 }];
    expect(layoutOf('Mine', saved).map((w) => w.id)).toEqual(['activity', 'status']);
    expect(layoutOf('Portfolio', null).map((w) => w.id)).toEqual(widgetsOf('Portfolio').map((w) => w.id));
    expect(layoutOf('Portfolio', [])).toEqual([]);
    expect(clean({ a: '', b: null, c: 0 })).toEqual({ c: '0' });
  });

  it('customize: moves and resizes with the arrow keys, removes, adds and saves (main)', () => {
    const f = TestBed.createComponent(Customize);
    f.componentRef.setInput('scope', 'Mine');
    f.componentRef.setInput('layout', [{ id: 'status', width: 1 }, { id: 'due', width: 1 }]);
    let saved: WidgetPlace[] | null | undefined;
    f.componentInstance.save.subscribe((l) => (saved = l));
    f.detectChanges();
    const el = f.nativeElement as HTMLElement;
    const press = (label: string, key: string) => el.querySelector(`[aria-label^="${label}"]`)!.dispatchEvent(new KeyboardEvent('keydown', { key }));
    const click = (text: string) => ([...el.querySelectorAll('button')].find((b) => (b.getAttribute('aria-label') ?? b.textContent!.trim()) === text)!.click(), f.detectChanges());
    press('Move Status breakdown', 'ArrowRight');
    press('Width of Overdue', 'ArrowRight');
    f.detectChanges();
    click('Add Recent activity');
    click('Remove Status breakdown');
    click('Save layout');
    expect(saved).toEqual([{ id: 'due', width: 2 }, { id: 'activity', width: 2 }]);
    click('Reset to default');
    expect(saved).toBeNull();
  });
});
