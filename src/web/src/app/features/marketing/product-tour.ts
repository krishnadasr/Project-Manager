import { ChangeDetectionStrategy, Component, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Shot } from './shot';

/** Real screens shown in the tour (screenshots of the app with demo data). Copy reviewed: false. */
const SCREENS = [
  { shot: 'dashboard', label: 'Dashboard', text: 'Open, blocked and overdue work across every project, with the oldest blocker on top.', slug: 'dashboard' },
  { shot: 'board', label: 'Board', text: 'Review and QA have columns of their own, and a blocked ticket says why.', slug: 'qa' },
  { shot: 'backlog', label: 'Sprint', text: 'Committed, done and remaining work, with the burndown right above the tickets.', slug: 'sprints' },
  { shot: 'drive', label: 'Drive', text: 'Specs and screenshots stay with the project, linked to the tickets that use them.', slug: 'drive' },
  { shot: 'timesheet', label: 'Timesheet', text: 'Time logged on tickets adds up to one week per person.', slug: 'time' },
] as const;

/** Home: the app itself, one screen at a time. Tabs move with the arrow keys. */
@Component({
  selector: 'app-product-tour',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, Shot],
  styles: `
    :host { display: flex; flex-direction: column; gap: 18px; position: relative; }
    .orb { width: 34%; left: -9%; top: 20%; opacity: 0.85; }
    .tabs { margin: 0; padding: 6px; gap: 4px; align-self: center; max-width: 100%; border-radius: 999px; overflow: visible; }
    .tabs button { min-height: 44px; padding: 0 18px; border: 0; border-radius: 999px; background: transparent; color: var(--mut); font: 600 15px var(--font); cursor: pointer; }
    .tabs button[aria-selected='true'] { background: var(--pri); color: var(--pri-ink); }
    .tabs button:focus-visible { outline-offset: -3px; }
    .tabs button[aria-selected='true']:focus-visible { outline-color: var(--pri-ink); }
    p { margin: 0; text-align: center; text-wrap: balance; }
    /* A 1280 px screen is unreadable at phone width: show its working area, cropped. */
    @media (max-width: 767px) {
      /* All five fit without scrolling: a scrolling strip drags its glass rim along and cuts the first tab. */
      .tabs { align-self: stretch; padding: 5px; gap: 0; border-radius: 999px; }
      .tabs button { flex: 1 1 auto; padding: 0 2px; font-size: clamp(12px, 3.6vw, 15px); }
      app-shot { --shot-ratio: 4 / 4.6; --shot-x: 37%; }
      .orb { width: 60%; }
    }
  `,
  template: `
    <div class="mk-orb orb" aria-hidden="true"></div>
    <div class="tabs lg" role="tablist" aria-label="App screens">
      @for (s of screens; track s.shot; let i = $index) {
        <button type="button" role="tab" [id]="'tour-' + i" aria-controls="tour-panel" [attr.aria-selected]="i === at()" [tabindex]="i === at() ? 0 : -1" (click)="at.set(i)" (keydown)="move($event)">{{ s.label }}</button>
      }
    </div>
    <div id="tour-panel" role="tabpanel" [attr.aria-labelledby]="'tour-' + at()" class="mk-section" style="gap:18px">
      @for (s of [screens[at()]]; track s.shot) {
        <app-shot [name]="s.shot" [alt]="'The ' + s.label.toLowerCase() + ' screen of the app, with demo data'" />
        <p class="mut">{{ s.text }} <a [routerLink]="['/features', s.slug]" [attr.aria-label]="'Learn more: ' + s.label">Learn more</a></p>
      }
    </div>
  `,
})
export class ProductTour {
  /** The screens. */
  protected readonly screens = SCREENS;
  /** Shown screen. */
  protected readonly at = signal(0);

  /**
   * Arrow keys, Home and End move between the tabs.
   * @param e The key event.
   */
  protected move(e: KeyboardEvent): void {
    const n = SCREENS.length;
    const to = { ArrowRight: this.at() + 1, ArrowLeft: this.at() - 1 + n, Home: 0, End: n - 1 }[e.key];
    if (to === undefined) return;
    e.preventDefault();
    this.at.set(to % n);
    (e.currentTarget as HTMLElement).parentElement?.querySelectorAll('button')[to % n].focus();
  }
}
