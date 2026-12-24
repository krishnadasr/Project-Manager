import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { FEATURES } from './features';

/** The feature cards (home and /features): one per registry entry, each with a small drawing of the real screen. */
@Component({
  selector: 'app-feature-grid',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink],
  styles: `
    .bento { display: grid; grid-template-columns: repeat(6, minmax(0, 1fr)); gap: var(--mk-gap); }
    .bento > a { grid-column: span 2; transition: transform 0.25s; }
    .bento > a:nth-child(-n + 2) { grid-column: span 3; }
    .bento > a:hover { transform: translateY(-4px); }
    .bento > a:hover h3 { text-decoration: underline; text-underline-offset: 4px; }
    .art { height: 152px; margin-bottom: 8px; padding: 16px; border-radius: 18px; background: var(--pri-soft); display: flex; flex-direction: column; justify-content: center; gap: 12px; overflow: hidden; font-size: 13px; line-height: 1.3; color: var(--ink); }
    .row { display: grid; grid-template-columns: 112px minmax(0, 1fr) 24px; gap: 12px; align-items: center; font-weight: 600; }
    .row span { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .bar { height: 8px; border-radius: 9px; background: var(--track); overflow: hidden; }
    .bar i { display: block; height: 100%; border-radius: inherit; background: var(--c); }
    svg { width: 100%; height: 100%; overflow: visible; }
    .chips { display: flex; flex-wrap: wrap; gap: 8px; align-items: center; }
    .chip { padding: 5px 11px; border-radius: 999px; font-weight: 600; background: rgb(var(--mk-lg-rgb)); box-shadow: 0 1px 2px var(--mk-edge-lo); }
    .chip.t { color: color-mix(in srgb, var(--c) 78%, var(--ink)); }
    .files { flex-direction: row; justify-content: flex-start; align-items: stretch; gap: 10px; }
    .file { flex: 1; min-width: 0; padding: 12px; border-radius: 12px; background: rgb(var(--mk-lg-rgb)); display: flex; flex-direction: column; justify-content: flex-end; gap: 3px; font-weight: 600; box-shadow: 0 1px 2px var(--mk-edge-lo); }
    .file::before { content: ''; width: 24px; height: 30px; margin-bottom: auto; border-radius: 5px; background: linear-gradient(160deg, var(--c), color-mix(in srgb, var(--c) 45%, transparent)); }
    .week { flex-direction: row; align-items: flex-end; justify-content: space-between; gap: 10px; }
    .week div { flex: 1; display: flex; flex-direction: column; justify-content: flex-end; align-items: center; gap: 6px; height: 100%; color: var(--mut); }
    .week i { width: 100%; max-width: 34px; border-radius: 8px; background: linear-gradient(180deg, var(--pri), color-mix(in srgb, var(--pri) 55%, transparent)); }
    @media (max-width: 1023px) { .bento > a:is(*, :nth-child(2)) { grid-column: span 3; } .bento > a:first-child { grid-column: 1 / -1; } }
    @media (max-width: 599px) { .bento > a:is(*, :nth-child(2)) { grid-column: 1 / -1; } .art { height: 136px; } }
    @media (prefers-reduced-motion: reduce) { .bento > a { transition: none; } }
  `,
  template: `
    <div class="bento">
      @for (f of features; track f.slug) {
        <a class="lg mk-card" [routerLink]="['/features', f.slug]">
          @switch (f.slug) {
            @case ('dashboard') {
              <div class="art" aria-hidden="true">
                <div class="row"><span>Checkout revamp</span><div class="bar" style="--c:var(--ok)"><i style="width:85%"></i></div><b class="num">85</b></div>
                <div class="row"><span>Mobile app</span><div class="bar" style="--c:var(--risk)"><i style="width:68%"></i></div><b class="num">68</b></div>
                <div class="row"><span>Public API</span><div class="bar" style="--c:var(--block)"><i style="width:44%"></i></div><b class="num">44</b></div>
              </div>
            }
            @case ('sprints') {
              <div class="art" aria-hidden="true">
                <svg viewBox="0 0 400 120" preserveAspectRatio="none" fill="none" stroke-width="3" stroke-linecap="round" stroke-linejoin="round">
                  <path d="M4 8 396 114" stroke="var(--mut)" stroke-dasharray="2 9" vector-effect="non-scaling-stroke" />
                  <path d="M4 8 60 14 116 42 172 46 228 74 270 78" stroke="var(--chart-1)" vector-effect="non-scaling-stroke" />
                </svg>
              </div>
            }
            @case ('qa') {
              <div class="art" aria-hidden="true">
                <div class="chips"><span class="chip">In review</span><span class="mut">→</span><span class="chip">Ready for QA</span></div>
                <div class="chips"><span class="chip t" style="--c:var(--ok)">Pass</span><span class="mut">or</span><span class="chip t" style="--c:var(--block)">Fail, reopened</span></div>
              </div>
            }
            @case ('drive') {
              <div class="art files" aria-hidden="true">
                <div class="file" style="--c:var(--pri)">Specs</div><div class="file" style="--c:var(--sand)">Designs</div><div class="file" style="--c:var(--chart-1)">Logs</div>
              </div>
            }
            @case ('time') {
              <div class="art week" aria-hidden="true">
                @for (d of week; track d.day) {
                  <div><i [style.height.%]="d.h"></i>{{ d.day }}</div>
                }
              </div>
            }
          }
          <h3>{{ f.name }}</h3>
          <div class="mut">{{ f.summary }}</div>
        </a>
      }
    </div>
  `,
})
export class FeatureGrid {
  /** Feature registry. */
  protected readonly features = FEATURES;
  /** Bars of the timesheet drawing. */
  protected readonly week = [{ day: 'Mon', h: 62 }, { day: 'Tue', h: 74 }, { day: 'Wed', h: 48 }, { day: 'Thu', h: 70 }, { day: 'Fri', h: 38 }];
}
