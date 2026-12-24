import { TestBed } from '@angular/core/testing';
import { HealthDemo, healthScore } from './health-demo';

describe('health score demo', () => {
  // The expected numbers follow HealthConfig in src/modules/Tickets/Application/HealthRules.cs.
  it('takes off points by the app’s rule, each capped', () => {
    expect(healthScore({ blocked: 0, reopened: 0, scope: 10, behind: 10 })).toMatchObject({ score: 100, band: 'Healthy' });
    expect(healthScore({ blocked: 4, reopened: 0, scope: 0, behind: 0 }).off.blocked).toBe(16);
    expect(healthScore({ blocked: 9, reopened: 90, scope: 200, behind: 90 })).toEqual({ off: { blocked: 20, reopened: 20, scope: 25, behind: 30 }, score: 5, band: 'Off track' });
  });

  it('has the same band limits (80 and 60)', () => {
    expect(healthScore({ blocked: 5, reopened: 0, scope: 0, behind: 0 }).band).toBe('Healthy');
    expect(healthScore({ blocked: 5, reopened: 2, scope: 0, behind: 0 }).band).toBe('At risk');
    expect(healthScore({ blocked: 5, reopened: 40, scope: 0, behind: 11 }).band).toBe('Off track');
  });

  it('updates the score when a slider moves', async () => {
    const f = TestBed.createComponent(HealthDemo);
    await f.whenStable();
    const el: HTMLElement = f.nativeElement;
    expect(el.querySelector('.n')?.textContent).toBe('85');
    const first = el.querySelector('input')!;
    first.value = '6';
    first.dispatchEvent(new Event('input'));
    await f.whenStable();
    expect(el.querySelector('.n')?.textContent).toBe('69');
    expect(el.querySelector('[role=status]')?.textContent).toContain('At risk');
  });
});
