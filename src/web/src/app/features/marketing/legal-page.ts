import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { LEGAL, LEGAL_HISTORY, LEGAL_PLACEHOLDERS } from './legal.config';
import { legalDoc } from './legal-docs';

/** /legal/:doc (canvas MktLegal): contents on the left, text on the right, version and change log, draft banner until reviewed. */
@Component({
  selector: 'app-legal-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink],
  styles: `
    .cols { display: grid; grid-template-columns: minmax(0, 1fr) minmax(0, 3fr); gap: 24px; align-items: start; }
    .toc { padding: 16px; display: flex; flex-direction: column; gap: 6px; position: sticky; top: 16px; }
    .toc h2 { margin: 0; font-size: 15px; }
    table { width: 100%; border-collapse: collapse; }
    @media (max-width: 820px) { .cols { grid-template-columns: minmax(0, 1fr); } .toc { position: static; } }
  `,
  template: `
    @if (!reviewed) {
      <div class="notice" role="note"><b>Draft, not legal advice, pending review.</b> Details marked [PLACEHOLDER] are not decided yet.</div>
    }
    <h1>{{ d().title }}</h1>
    <div class="mut">Last updated: {{ current().date }} · Version {{ current().version }}</div>
    <div class="cols">
      <nav class="box toc" aria-label="Contents">
        <h2>Contents</h2>
        @for (s of d().sections; track s.id) {
          <a [routerLink]="[]" [fragment]="s.id">{{ s.h }}</a>
        }
      </nav>
      <article class="mk-prose">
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
            <table class="table keep">
              <thead><tr><th scope="col">Service</th><th scope="col">Purpose</th><th scope="col">Region</th><th scope="col">Data</th></tr></thead>
              <tbody>
                @for (v of s.services; track v.id) {
                  <tr><td>{{ v.name }} ({{ v.provider }})</td><td>{{ v.purpose }}</td><td>{{ v.region }}</td><td>{{ v.data }}</td></tr>
                }
              </tbody>
            </table>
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
