import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Badge } from '../../shared/ui/avatar-badge';
import { Button } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { PRICING } from './pricing';

/** The three plans from the pricing config (home and /pricing). */
@Component({
  selector: 'app-plan-cards',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, Button, Badge, Icon],
  styles: `
    .mk-card { gap: 16px; }
    .head { display: flex; flex-wrap: wrap; gap: 10px; align-items: center; min-height: 28px; }
    .price { font: 800 clamp(40px, 4vw, 52px)/1 var(--display); letter-spacing: -0.045em; }
    .cost { display: flex; flex-wrap: wrap; align-items: baseline; gap: 4px 8px; }
    ul { list-style: none; margin: 0; padding: 0; display: grid; gap: 10px; }
    li { display: flex; gap: 10px; align-items: flex-start; }
    li app-icon { margin-top: 4px; color: var(--ok); }
    .btn { margin-top: auto; }
    /* Narrow columns: every head takes two lines, so the prices stay level. */
    @media (min-width: 700px) and (max-width: 900px) { .head { min-height: 64px; align-content: flex-start; } }
  `,
  template: `
    <div class="mk-grid">
      @for (p of pricing.plans; track p.id) {
        <section class="lg mk-card" [attr.aria-labelledby]="'plan-' + p.id">
          <div class="head">
            <h3 [id]="'plan-' + p.id">{{ p.name }}</h3>
            @if (p.price > 0 && !pricing.billingLive) {
              <app-badge tone="ok">Free during beta</app-badge>
            }
          </div>
          <div class="cost"><span class="price num">\${{ p.price }}</span><span class="mut small">per user / month</span></div>
          <ul>
            @for (h of p.highlights; track h) {
              <li><app-icon name="check" [size]="18" />{{ h }}</li>
            }
          </ul>
          @if (p.price === 0) {
            <a appButton="primary" routerLink="/join-beta">Join the beta</a>
          } @else {
            <a appButton routerLink="/join-beta" [queryParams]="{ plan: p.id }" [attr.aria-label]="'Notify me about ' + p.name">Notify me</a>
          }
        </section>
      }
    </div>
  `,
})
export class PlanCards {
  /** Pricing config. */
  protected readonly pricing = PRICING;
}
