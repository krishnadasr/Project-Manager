import { isPlatformBrowser } from '@angular/common';
import { ChangeDetectionStrategy, Component, PLATFORM_ID, inject } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { Button } from '../../shared/ui/button';
import { Consent } from './consent';
import { FEATURES } from './features';
import { Shot } from './shot';

/** Real customer quotes only. Empty until the beta gives some: the section stays hidden. */
const QUOTES: { text: string; who: string }[] = [];

/** Home page (canvas MktHome). Copy reviewed: false. */
@Component({
  selector: 'app-home',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, Button, Shot],
  template: `
    <section class="mk-hero">
      <h1>Know where every software project stands, without a status meeting</h1>
      <p class="mut">
        Project management built only for software teams: sprints, a real QA workflow, a Drive per project and a Super Dashboard that scores each
        project’s health from 0 to 100.
      </p>
      <div class="mk-ctas">
        <a appButton="primary" routerLink="/join-beta">Join the beta</a>
        <a appButton routerLink="/features">See the features</a>
      </div>
      <p class="small mut">Have an invite code? <a routerLink="/app/sign-up" (click)="consent.event('signup_start')">Create your workspace</a></p>
    </section>

    <app-shot name="dashboard" alt="The Super Dashboard with project health scores and the pulse strip" [eager]="true" />

    <section class="mk-section" aria-labelledby="what">
      <h2 id="what">What makes it different</h2>
      <div class="mk-grid">
        @for (f of features; track f.slug) {
          <a class="box mk-card" [routerLink]="['/features', f.slug]">
            <h3>{{ f.name }}</h3>
            <div class="mut">{{ f.summary }}</div>
          </a>
        }
        <div class="box mk-card">
          <h3>For software teams only</h3>
          <div class="mut">No marketing or HR templates: tickets, bugs, sprints and QA states are the whole product.</div>
        </div>
      </div>
    </section>

    <section class="mk-section" aria-labelledby="how">
      <h2 id="how">How it works</h2>
      <ol class="mk-steps mk-grid">
        <li class="box mk-card"><h3>Create a workspace</h3><div class="mut">Sign up, name your organization and invite your team by email.</div></li>
        <li class="box mk-card"><h3>Plan a sprint</h3><div class="mut">Add tickets to the backlog, estimate them and start the sprint.</div></li>
        <li class="box mk-card"><h3>Watch the health score</h3><div class="mut">Blockers, reopens and scope changes show up on the dashboard as they happen.</div></li>
      </ol>
    </section>

    @if (quotes.length) {
      <section class="mk-section" aria-labelledby="quotes">
        <h2 id="quotes">What beta teams say</h2>
        <div class="mk-grid">
          @for (q of quotes; track q.who) {
            <figure class="box mk-card"><blockquote>{{ q.text }}</blockquote><figcaption class="mut">{{ q.who }}</figcaption></figure>
          }
        </div>
      </section>
    }

    <section class="box mk-card" aria-labelledby="cta">
      <h2 id="cta">Start free today</h2>
      <div class="mut">Free for up to 10 users. No card needed. Paid plans are free during the beta.</div>
      <div class="mk-ctas">
        <a appButton="primary" routerLink="/join-beta">Join the beta</a>
        <a appButton routerLink="/pricing">See pricing</a>
      </div>
    </section>
  `,
})
export class Home {
  /** Feature registry. */
  protected readonly features = FEATURES;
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
