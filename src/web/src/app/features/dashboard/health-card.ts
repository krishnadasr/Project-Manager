import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Health, HealthLine } from '../../core/api/work';
import { Card } from '../../shared/ui/card';

/**
 * Token colour of a health band (Healthy / At risk / Off track).
 * @param band The band name.
 */
export function bandColor(band: string | null | undefined): string {
  return band === 'Healthy' ? 'var(--ok)' : band === 'At risk' ? 'var(--risk)' : band === 'Off track' ? 'var(--block)' : 'var(--mut)';
}

/** Project health card (FR-7.4, FR-8.3): clear glass, score, band and every deduction with a link to its list. */
@Component({
  selector: 'app-health-card',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Card, RouterLink],
  styles: `
    .top { display: flex; align-items: center; gap: 14px; }
    .score { font-size: 40px; font-weight: 700; letter-spacing: -0.03em; line-height: 1; }
    .band { font-weight: 600; white-space: nowrap; }
    ul { list-style: none; margin: 10px 0 0; padding: 0; display: flex; flex-direction: column; gap: 6px; }
    li { display: flex; gap: 8px; align-items: baseline; }
    .pts { font-weight: 600; min-width: 34px; color: var(--block); }
    svg { width: 100%; height: 36px; margin-top: 8px; }
    polyline { fill: none; stroke-width: 2; }
  `,
  template: `
    <app-card [clear]="true">
      <div class="top">
        <h2 style="margin:0;font-size:14px;font-weight:600;flex-grow:1">Project health</h2>
        @if (health().score !== null) {
          <span class="score num" [style.color]="color()">{{ health().score }}</span>
          <span class="band" [style.color]="color()">{{ health().band }}</span>
        }
      </div>
      @if (health().score === null) {
        <div class="mut small" style="margin-top:8px">Not enough data yet. The score starts with an active sprint or 5 open tickets.</div>
      } @else {
        <ul>
          @for (l of health().lines; track l.factor) {
            <li class="small">
              <span class="pts num">−{{ l.points }}</span>
              <a [routerLink]="link(l)" [queryParams]="query(l)">{{ l.text }}</a>
            </li>
          } @empty {
            <li class="small mut">Nothing is pulling the score down.</li>
          }
        </ul>
        @if (trend(); as t) {
          <svg viewBox="0 0 100 36" preserveAspectRatio="none" role="img" [attr.aria-label]="'Health over the last ' + health().history.length + ' days'">
            <polyline [attr.points]="t" [style.stroke]="color()" vector-effect="non-scaling-stroke" />
          </svg>
        }
      }
    </app-card>
  `,
})
export class HealthCard {
  /** The project. */
  readonly projectId = input.required<string>();
  /** Its health from GET /api/projects/{id}/health. */
  readonly health = input.required<Health>();
  /** Band colour. */
  protected readonly color = computed(() => bandColor(this.health().band));
  /** Trend line points (0–100 → 36–0), or null with fewer than 2 scored days. */
  protected readonly trend = computed(() => {
    const days = this.health().history.filter((d) => d.score !== null);
    if (days.length < 2) return null;
    return days.map((d, i) => `${(i / (days.length - 1)) * 100},${36 - ((d.score ?? 0) / 100) * 36}`).join(' ');
  });

  /**
   * Where a line's filtered list lives: blockers and reopens on the board, slip and scope in the backlog.
   * @param l The deduction line.
   */
  protected link(l: HealthLine): unknown[] {
    return l.factor === 'Slip' || l.factor === 'Scope' ? ['/app/projects', this.projectId(), 'backlog'] : ['/app/projects', this.projectId()];
  }

  /**
   * Query params for the line's list (blockers → blocked only).
   * @param l The deduction line.
   */
  protected query(l: HealthLine): Record<string, string> | null {
    return l.factor === 'Blockers' ? { blocked: '1' } : null;
  }
}
