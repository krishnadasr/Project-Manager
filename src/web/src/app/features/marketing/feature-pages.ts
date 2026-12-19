import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Button } from '../../shared/ui/button';
import { Consent } from './consent';
import { FEATURES } from './features';
import { Shot } from './shot';

/** /features: every feature from the registry. */
@Component({
  selector: 'app-features-index',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink],
  template: `
    <section class="mk-hero">
      <h1>Features for software teams</h1>
      <p class="mut">Everything below is in the app today, in the private beta.</p>
    </section>
    <div class="mk-grid">
      @for (f of features; track f.slug) {
        <a class="box mk-card" [routerLink]="['/features', f.slug]">
          <h2>{{ f.name }}</h2>
          <div class="mut">{{ f.summary }}</div>
        </a>
      }
    </div>
  `,
})
export class FeaturesIndex {
  /** Feature registry. */
  protected readonly features = FEATURES;
}

/** /features/:slug (canvas MktFeature): one page per registry entry; route data carries the slug. */
@Component({
  selector: 'app-feature-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, Button, Shot],
  template: `
    @if (f(); as f) {
      <nav class="mk-crumbs mut" aria-label="Breadcrumb"><a routerLink="/features">Features</a> / {{ f.name }}</nav>
      <section class="mk-hero">
        <h1>{{ f.h1 }}</h1>
        <p class="mut">{{ f.intro }}</p>
        <div class="mk-ctas">
          <a appButton="primary" routerLink="/join-beta">Join the beta</a>
          <a appButton routerLink="/app/sign-up" (click)="consent.event('signup_start')">I have an invite code</a>
        </div>
      </section>
      @for (s of f.sections; track s.title; let odd = $odd) {
        <div [class.mk-split]="!!s.shot">
          <section class="box mk-card" [style.order]="odd ? 2 : 0">
            <h2>{{ s.title }}</h2>
            <div class="mut">{{ s.body }}</div>
          </section>
          @if (s.shot) {
            <app-shot [name]="s.shot" [alt]="f.name + ': ' + s.title" />
          }
        </div>
      }
      <section class="box mk-card" aria-labelledby="related">
        <h2 id="related">Related</h2>
        <div class="mk-ctas">
          @for (o of others(); track o.slug) {
            <a [routerLink]="['/features', o.slug]">{{ o.name }}</a>
          }
          <a routerLink="/pricing">Pricing</a>
        </div>
      </section>
    }
  `,
})
export class FeaturePage {
  /** Feature slug (route data). */
  readonly feature = input.required<string>();
  /** The feature. */
  protected readonly f = computed(() => FEATURES.find((x) => x.slug === this.feature()));
  /** The other features (internal links). */
  protected readonly others = computed(() => FEATURES.filter((x) => x.slug !== this.feature()));
  /** Conversion events. */
  protected readonly consent = inject(Consent);
}
