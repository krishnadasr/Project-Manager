import { isPlatformBrowser } from '@angular/common';
import { ChangeDetectionStrategy, Component, PLATFORM_ID, inject } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { Button } from '../../shared/ui/button';
import { Icon, IconName } from '../../shared/ui/icon';
import { Consent } from './consent';
import { Cta } from './cta';
import { FeatureGrid } from './feature-grid';
import { HealthDemo } from './health-demo';
import { PlanCards } from './plan-cards';
import { ProductTour } from './product-tour';

/** Real customer quotes only. Empty until the beta gives some: the section stays hidden. */
const QUOTES: { text: string; who: string }[] = [];

/** Smaller things that are in the app today; nothing here may be a plan. Copy reviewed: false. */
const MORE: { icon: IconName; name: string; text: string }[] = [
  { icon: 'qa', name: 'Test cases and runs', text: 'A failed test becomes a bug in one click.' },
  { icon: 'releases', name: 'Releases and milestones', text: 'Target dates with progress.' },
  { icon: 'workload', name: 'Workload and capacity', text: 'See who is over capacity.' },
  { icon: 'dashboard', name: 'Cycle and lead time', text: 'Trends per project.' },
  { icon: 'search', name: 'Search everything', text: 'Ctrl K, from any screen.' },
  { icon: 'workflow', name: 'Your own workflow', text: 'Custom fields and statuses.' },
  { icon: 'myDay', name: 'Async standup', text: 'Prefilled from today’s tickets.' },
  { icon: 'people', name: 'Two-factor and audit log', text: 'Admins can require 2FA.' },
];

/** Home page. Layout differs from canvas MktHome: docs/landing-redesign/DECISIONS.md. Copy reviewed: false. */
@Component({
  selector: 'app-home',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, Button, Icon, Cta, FeatureGrid, HealthDemo, PlanCards, ProductTour],
  styles: `
    .hero { display: grid; grid-template-columns: minmax(0, 1.12fr) minmax(0, 0.88fr); gap: clamp(32px, 5vw, 80px); align-items: center; }
    .center { align-self: center; align-items: center; text-align: center; }
    ul, ol { list-style: none; margin: 0; padding: clamp(20px, 2.6vw, 32px); display: grid; }
    .more { grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 24px 20px; }
    .more li { display: flex; gap: 12px; }
    .more app-icon { margin-top: 2px; color: var(--sand-ink); }
    .steps { grid-template-columns: repeat(3, minmax(0, 1fr)); gap: clamp(24px, 4vw, 56px); counter-reset: s; }
    .steps li { counter-increment: s; display: flex; flex-direction: column; gap: 8px; }
    .steps li::before { content: counter(s); font: 800 44px/1 var(--display); letter-spacing: -0.04em; color: var(--sand-ink); }
    @media (max-width: 1023px) { .hero { grid-template-columns: minmax(0, 1fr); } .more { grid-template-columns: repeat(2, minmax(0, 1fr)); } }
    @media (max-width: 767px) { .steps { grid-template-columns: minmax(0, 1fr); } }
    @media (max-width: 479px) { .more { grid-template-columns: minmax(0, 1fr); } }
  `,
  template: `
    <section class="hero">
      <div class="mk-hero">
        <h1>Know where every software project stands, without a status meeting</h1>
        <p class="mk-lead">
          Project management built only for software teams: sprints, a real QA workflow, a Drive per project and a Super Dashboard that scores each
          project’s health from 0 to 100.
        </p>
        <div class="mk-ctas">
          <a appButton="primary" routerLink="/join-beta">Join the beta</a>
          <a appButton routerLink="/features">See the features</a>
        </div>
        <div class="small mut">Free for up to 10 users. Have an invite code? <a routerLink="/app/sign-up" (click)="consent.event('signup_start')">Create your workspace</a></div>
      </div>
      <app-health-demo />
    </section>

    <section class="mk-section" aria-labelledby="tour">
      <div class="mk-sechead center">
        <h2 id="tour">See the work, not a report about it</h2>
        <p class="mk-lead">These are the app’s own screens, in the beta today.</p>
      </div>
      <app-product-tour />
    </section>

    <section class="mk-section" aria-labelledby="what">
      <div class="mk-sechead">
        <h2 id="what">Tickets, sprints and QA are the whole product</h2>
        <p class="mk-lead">For software teams only: no marketing boards or HR templates to switch off first.</p>
      </div>
      <app-feature-grid />
      <ul class="more lg">
        @for (m of more; track m.name) {
          <li><app-icon [name]="m.icon" [size]="22" /><div><b>{{ m.name }}</b><div class="mut small">{{ m.text }}</div></div></li>
        }
      </ul>
    </section>

    <section class="mk-section" aria-labelledby="how">
      <h2 id="how">From sign-up to a live score</h2>
      <ol class="steps lg">
        <li><h3>Create a workspace</h3><div class="mut">Sign up, name your organization and invite your team by email.</div></li>
        <li><h3>Plan a sprint</h3><div class="mut">Add tickets to the backlog, estimate them and start the sprint.</div></li>
        <li><h3>Watch the health score</h3><div class="mut">Blockers, reopens and scope changes show up on the dashboard as they happen.</div></li>
      </ol>
    </section>

    @if (quotes.length) {
      <section class="mk-section" aria-labelledby="quotes">
        <h2 id="quotes">What beta teams say</h2>
        <div class="mk-grid">
          @for (q of quotes; track q.who) {
            <figure class="lg mk-card" style="margin:0"><blockquote style="margin:0">{{ q.text }}</blockquote><figcaption class="mut">{{ q.who }}</figcaption></figure>
          }
        </div>
      </section>
    }

    <section class="mk-section" aria-labelledby="plans">
      <div class="mk-sechead">
        <h2 id="plans">Start free, pay when the team grows</h2>
        <p class="mk-lead">Prices are per user per month, billed yearly. <a routerLink="/pricing">Compare the plans</a></p>
      </div>
      <app-plan-cards />
    </section>

    <app-cta />
  `,
})
export class Home {
  /** Smaller features. */
  protected readonly more = MORE;
  /** Real quotes (none yet). */
  protected readonly quotes = QUOTES;
  /** Conversion events. */
  protected readonly consent = inject(Consent);

  constructor() {
    // A beta PWA installed before the /app move still launches at "/": send it to the app, not the landing page.
    if (isPlatformBrowser(inject(PLATFORM_ID)) && matchMedia('(display-mode: standalone)').matches) {
      void inject(Router).navigateByUrl('/app', { replaceUrl: true });
    }
  }
}
