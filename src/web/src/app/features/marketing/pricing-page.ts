import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { Consent } from './consent';
import { Cta } from './cta';
import { PlanCards } from './plan-cards';
import { PRICING } from './pricing';
import { PRICING_FAQ } from './pricing-faq';

/** /pricing (canvas MktPricing): plans, limits and FAQ from the pricing config. No billing until Week 8. */
@Component({
  selector: 'app-pricing-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'mk-tight' },
  imports: [Cta, PlanCards],
  styles: `
    .wrap { padding: clamp(18px, 2.4vw, 32px); }
    table { width: 100%; border-collapse: collapse; font-size: 15px; }
    th, td { padding: 14px 10px; text-align: left; border-top: 1px solid var(--line); }
    thead th { border-top: 0; font: 700 17px var(--display); }
    tbody th { font-weight: 500; color: var(--mut); }
    td { font-weight: 600; }
    .faq { display: grid; gap: 12px; }
    details { padding: 0 clamp(18px, 2.4vw, 28px); border-radius: 22px; }
    summary { display: flex; justify-content: space-between; align-items: center; gap: 16px; min-height: 60px; padding: 10px 0; font-weight: 600; font-size: 17px; cursor: pointer; list-style: none; }
    summary::-webkit-details-marker { display: none; }
    summary::after { content: '+'; font: 500 26px/1 var(--display); color: var(--mut); }
    details[open] summary::after { content: '−'; }
    details p { margin: 0 0 20px; max-width: 72ch; }
    @media (max-width: 479px) { .wrap { padding: 12px 10px; } table { font-size: 13px; } th, td { padding: 12px 4px; } thead th { font-size: 14px; } }
  `,
  template: `
    <section class="mk-hero">
      <h1>Simple pricing for software teams</h1>
      <p class="mk-lead">Prices are per user per month, billed yearly. Every plan includes unlimited projects and tickets.</p>
    </section>
    <section aria-labelledby="plans">
      <h2 id="plans" class="sr-only">Plans</h2>
      <app-plan-cards />
    </section>

    <section class="mk-section" aria-labelledby="compare">
      <h2 id="compare">Compare plans</h2>
      <div class="lg wrap">
        <table>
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
      </div>
    </section>

    <section class="mk-section" aria-labelledby="faq">
      <h2 id="faq">Questions</h2>
      <div class="faq">
        @for (q of faq; track q.q; let first = $first) {
          <details class="lg" [open]="first"><summary>{{ q.q }}</summary><p class="mut">{{ q.a }}</p></details>
        }
      </div>
    </section>
    <app-cta />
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
