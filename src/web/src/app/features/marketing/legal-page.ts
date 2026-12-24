import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';
import { LEGAL, LEGAL_HISTORY, LEGAL_PLACEHOLDERS } from './legal.config';
import { LEGAL_LINKS, legalDoc } from './legal-docs';

/** /legal/:doc (canvas MktLegal): contents on the left, text on the right, version and change log, draft banner until reviewed. */
@Component({
  selector: 'app-legal-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'mk-tight' },
  imports: [RouterLink, RouterLinkActive],
  styles: `
    .meta { font-size: 15px; }
    .cols { display: grid; grid-template-columns: 264px minmax(0, 1fr); gap: var(--mk-gap); align-items: start; }
    .toc { padding: 22px 14px; display: flex; flex-direction: column; position: sticky; top: 92px; font-size: 15px; }
    .toc h2 { padding: 0 10px 8px; font-size: 16px; letter-spacing: 0; }
    .toc a { display: flex; align-items: center; min-height: 38px; padding: 6px 10px; border-radius: 12px; line-height: 1.35; color: var(--mut); text-decoration: none; }
    .toc a:hover { background: var(--pri-soft); color: var(--ink); }
    .sheet { padding: clamp(22px, 4vw, 56px); --mk-lg-drop: 0.3; }
    .sheet h2 { margin-top: 30px; font-size: 22px; }
    .sheet h2:first-child { margin-top: 0; }
    .services { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(100%, 260px), 1fr)); gap: 14px; margin: 0; padding: 0; list-style: none; max-width: none; }
    .services li { padding: 18px; border-radius: 18px; background: var(--pri-soft); }
    dl { margin: 8px 0 0; }
    dt { margin-top: 8px; font-size: 14px; color: var(--mut); }
    dd { margin: 0; line-height: 1.5; }
    @media (max-width: 900px) { .cols { grid-template-columns: minmax(0, 1fr); } .toc { position: relative; top: 0; } }
  `,
  template: `
    <section class="mk-hero">
      @if (!reviewed) {
        <div class="notice small" role="note"><b>Draft, not legal advice, pending review.</b> Details marked [PLACEHOLDER] are not decided yet.</div>
      }
      <h1>{{ d().title }}</h1>
      <div class="mut meta">Last updated: {{ current().date }} · Version {{ current().version }}</div>
    </section>
    <nav class="mk-tags" aria-label="Legal documents">
      @for (l of docs; track l.id) {
        <a class="lg" [routerLink]="'/legal/' + l.id" routerLinkActive="on" ariaCurrentWhenActive="page">{{ l.name }}</a>
      }
    </nav>
    <div class="cols">
      <nav class="lg toc" aria-label="Contents">
        <h2>Contents</h2>
        @for (s of d().sections; track s.id) {
          <a [routerLink]="[]" [fragment]="s.id">{{ s.h }}</a>
        }
        <a [routerLink]="[]" fragment="history">Version history</a>
      </nav>
      <article class="lg sheet mk-prose">
        @for (s of d().sections; track s.id) {
          <h2 [id]="s.id">{{ s.h }}</h2>
          @for (p of s.paras; track $index) {
            <p>{{ p }}</p>
          }
          @if (s.list) {
            <ul>
              @for (li of s.list; track $index) {
                <li>{{ li }}</li>
              }
            </ul>
          }
          @if (s.services) {
            <ul class="services">
              @for (v of s.services; track v.id) {
                <li>
                  <b>{{ v.name }} ({{ v.provider }})</b>
                  <dl><dt>Purpose</dt><dd>{{ v.purpose }}</dd><dt>Region</dt><dd>{{ v.region }}</dd><dt>Data</dt><dd>{{ v.data }}</dd></dl>
                </li>
              }
            </ul>
          }
        }
        <h2 id="history">Version history</h2>
        <ul>
          @for (v of history(); track v.version) {
            <li>{{ v.version }} ({{ v.date }}): {{ v.change }}</li>
          }
        </ul>
      </article>
    </div>
  `,
})
export class LegalPage {
  /** All legal pages (same names as the footer). */
  protected readonly docs = LEGAL_LINKS;
  /** Document id (route data). */
  readonly doc = input.required<string>();
  /** The document. */
  protected readonly d = computed(() => legalDoc(this.doc()));
  /** Its change log, newest first. */
  protected readonly history = computed(() => LEGAL_HISTORY[this.doc()] ?? []);
  /** Current version. */
  protected readonly current = computed(() => this.history()[0]);
  /** False until the legal check and while any [PLACEHOLDER] remains: shows the draft banner. */
  protected readonly reviewed = LEGAL.reviewed && LEGAL_PLACEHOLDERS.length === 0;
}
