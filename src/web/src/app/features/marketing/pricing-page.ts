import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Badge } from '../../shared/ui/avatar-badge';
import { Button } from '../../shared/ui/button';
import { Consent } from './consent';
import { PRICING } from './pricing';
import { PRICING_FAQ } from './pricing-faq';

/** /pricing (canvas MktPricing): plans, limits and FAQ from the pricing config. No billing until Week 8. */
@Component({
  selector: 'app-pricing-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, Button, Badge],
  styles: `
    .price { font-size: 28px; font-weight: 700; color: var(--ink); }
    ul { margin: 0; padding-left: 18px; display: flex; flex-direction: column; gap: 4px; }
    .table { width: 100%; border-collapse: collapse; }
    dt { font-weight: 600; }
    dd { margin: 4px 0 14px; }
  `,
  template: `
    <section class="mk-hero">
      <h1>Simple pricing for software teams</h1>
      <p class="mut">Prices are per user per month, billed yearly. Every plan includes unlimited projects and tickets.</p>
    </section>
    <div class="mk-grid">
      @for (p of pricing.plans; track p.id) {
        <section class="box mk-card" [attr.aria-labelledby]="'plan-' + p.id">
          <div class="row-wrap" style="gap:8px;align-items:center">
            <h2 [id]="'plan-' + p.id">{{ p.name }}</h2>
            @if (p.price > 0 && !pricing.billingLive) {
              <app-badge tone="ok">Free during beta</app-badge>
            }
          </div>
          <div><span class="price num">\${{ p.price }}</span> <span class="mut">per user / month</span></div>
          <ul class="mut">
            @for (h of p.highlights; track h) {
              <li>{{ h }}</li>
            }
          </ul>
          @if (p.price === 0) {
            <a appButton="primary" routerLink="/join-beta">Join the beta</a>
          } @else {
            <a appButton routerLink="/join-beta" [queryParams]="{ plan: p.id }">Notify me</a>
          }
        </section>
      }
    </div>

    <section class="box mk-card" aria-labelledby="compare">
      <h2 id="compare">Compare plans</h2>
      <table class="table keep">
        <thead>
          <tr><th scope="col">Limit</th>@for (p of pricing.plans; track p.id) {<th scope="col">{{ p.name }}</th>}</tr>
        </thead>
        <tbody>
          <tr><th scope="row">Users</th>@for (p of pricing.plans; track p.id) {<td>{{ p.maxUsers ?? 'Unlimited' }}</td>}</tr>
          <tr><th scope="row">Custom fields per project</th>@for (p of pricing.plans; track p.id) {<td>{{ p.maxCustomFields ?? 'Unlimited' }}</td>}</tr>
          <tr><th scope="row">Storage</th>@for (p of pricing.plans; track p.id) {<td>{{ p.storageGb }} GB</td>}</tr>
          <tr><th scope="row">Largest file</th>@for (p of pricing.plans; track p.id) {<td>{{ pricing.maxFileMb }} MB</td>}</tr>
        </tbody>
      </table>
    </section>

    <section class="box mk-card" aria-labelledby="faq">
      <h2 id="faq">Questions</h2>
      <dl>
        @for (q of faq; track q.q) {
          <dt>{{ q.q }}</dt>
          <dd class="mut">{{ q.a }}</dd>
        }
      </dl>
    </section>
  `,
})
export class PricingPage {
  /** Pricing config. */
  protected readonly pricing = PRICING;
  /** FAQ (also sent as FAQPage JSON-LD). */
  protected readonly faq = PRICING_FAQ;

  constructor() {
    inject(Consent).event('pricing_view');
  }
}
