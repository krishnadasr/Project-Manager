import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Button } from '../../shared/ui/button';
import { Clip } from './clip';
import { Consent } from './consent';
import { Cta } from './cta';
import { FeatureGrid } from './feature-grid';
import { FEATURES } from './features';
import { Shot } from './shot';

/** /features: every feature from the registry. */
@Component({
  selector: 'app-features-index',
  host: { class: 'mk-tight' },
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Cta, FeatureGrid],
  template: `
    <section class="mk-hero">
      <h1>Features for software teams</h1>
      <p class="mk-lead">Everything below is in the app today, in the private beta.</p>
    </section>
    <section aria-labelledby="all"><h2 id="all" class="sr-only">All features</h2><app-feature-grid /></section>
    <app-cta />
  `,
})
export class FeaturesIndex {}

/** /features/:slug (canvas MktFeature): one page per registry entry; route data carries the slug. */
@Component({
  selector: 'app-feature-page',
  host: { class: 'mk-tight' },
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, Button, Clip, Cta, Shot],
  styles: `
    .screen { position: relative; }
    .mk-orb { width: min(34%, 380px); right: -5%; top: -13%; }
    .h { font-size: 19px; line-height: 1.3; letter-spacing: -0.015em; font-weight: 700; }
    @media (max-width: 767px) { app-shot { --shot-ratio: 4 / 4.6; --shot-x: 37%; } }
  `,
  template: `
    @if (f(); as f) {
      <section class="mk-hero">
        <nav class="mk-crumbs mut" aria-label="Breadcrumb"><a routerLink="/features">Features</a> / {{ f.name }}</nav>
        <h1>{{ f.h1 }}</h1>
        <p class="mk-lead">{{ f.intro }}</p>
        <div class="mk-ctas">
          <a appButton="primary" routerLink="/join-beta">Join the beta</a>
          <a appButton routerLink="/app/sign-up" (click)="consent.event('signup_start')">I have an invite code</a>
        </div>
      </section>
      <div class="screen">
        <span class="mk-orb" aria-hidden="true"></span>
        @if (f.clip; as c) {
          <app-clip [name]="c.name" [caption]="c.caption" [alt]="f.name + ', shown in the app with demo data'" />
        } @else {
          <app-shot [name]="shot()" [alt]="f.name + ': ' + f.sections[0].title" />
        }
      </div>
      <div class="mk-grid" [class.two]="f.sections.length === 2">
        @for (s of f.sections; track s.title) {
          <section class="lg mk-card">
            <h2 class="h">{{ s.title }}</h2>
            <div class="mut">{{ s.body }}</div>
          </section>
        }
      </div>
      <nav aria-labelledby="related" class="mk-section" style="gap:18px">
        <h2 id="related">More features</h2>
        <div class="mk-tags">
          @for (o of others(); track o.slug) {
            <a class="lg" [routerLink]="['/features', o.slug]">{{ o.name }}</a>
          }
          <a class="lg" routerLink="/pricing">Pricing</a>
        </div>
      </nav>
      <app-cta />
    }
  `,
})
export class FeaturePage {
  /** Feature slug (route data). */
  readonly feature = input.required<string>();
  /** The feature. */
  protected readonly f = computed(() => FEATURES.find((x) => x.slug === this.feature()));
  /** Its screenshot. */
  protected readonly shot = computed(() => this.f()?.sections.find((s) => s.shot)?.shot ?? 'dashboard');
  /** The other features (internal links). */
  protected readonly others = computed(() => FEATURES.filter((x) => x.slug !== this.feature()));
  /** Conversion events. */
  protected readonly consent = inject(Consent);
}
