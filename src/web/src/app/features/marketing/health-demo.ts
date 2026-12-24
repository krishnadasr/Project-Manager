import { ChangeDetectionStrategy, Component, computed, signal } from '@angular/core';

/** Inputs of the demo, in the units a team would say them. */
export interface HealthInputs {
  /** Tickets blocked for more than 3 days. */
  blocked: number;
  /** Reopen rate over 14 days, %. */
  reopened: number;
  /** Scope added after the sprint started, %. */
  scope: number;
  /** Behind the ideal burndown line, %. */
  behind: number;
}

/** Between 0 and max. */
const cap = (v: number, max: number) => Math.min(max, Math.max(0, Math.round(v)));

/**
 * The real health score rule. Same numbers as HealthConfig in src/modules/Tickets/Application/HealthRules.cs: keep the two in step.
 * @param i The inputs.
 * @returns Points taken off per input, the score and its band.
 */
export function healthScore(i: HealthInputs) {
  const off = { blocked: cap(i.blocked * 4, 20), reopened: cap(i.reopened * 0.5, 20), scope: cap((i.scope - 10) / 2, 25), behind: cap(i.behind - 10, 30) };
  const score = Math.max(0, 100 - off.blocked - off.reopened - off.scope - off.behind);
  return { off, score, band: score >= 80 ? 'Healthy' : score >= 60 ? 'At risk' : 'Off track' };
}

/** Home hero: a working health score. The visitor moves the inputs and sees what the app would show. */
@Component({
  selector: 'app-health-demo',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[style.--tone]': 'tone()' },
  styles: `
    :host { display: block; position: relative; }
    .orb { width: min(88%, 480px); right: -16%; top: -13%; }
    .drop { width: 22%; left: -9%; bottom: -5%; }
    .panel { padding: clamp(20px, 2.2vw, 30px); display: flex; flex-direction: column; gap: 18px; }
    .top { display: flex; align-items: center; gap: clamp(14px, 2vw, 26px); }
    .dial { position: relative; flex: none; width: clamp(124px, 13vw, 164px); aspect-ratio: 1; display: grid; place-items: center; }
    svg { position: absolute; inset: 0; width: 100%; height: 100%; transform: rotate(135deg); }
    circle { fill: none; stroke-width: 9; stroke-linecap: round; stroke: var(--track); }
    circle + circle { stroke: var(--tone); transition: stroke-dashoffset 0.35s, stroke 0.35s; }
    .n { font: 800 clamp(46px, 4.6vw, 60px)/1 var(--display); letter-spacing: -0.05em; }
    .what { display: flex; flex-direction: column; gap: 6px; align-items: flex-start; min-width: 0; }
    .band { font: 800 clamp(21px, 2vw, 27px)/1.15 var(--display); letter-spacing: -0.025em; color: color-mix(in srgb, var(--tone) 78%, var(--ink)); }
    .rows { display: grid; gap: 10px; }
    label { display: grid; grid-template-columns: minmax(0, 1fr) auto; column-gap: 12px; align-items: baseline; font-size: 14px; }
    .cost { font-weight: 700; }
    .cost.none { color: var(--mut); font-weight: 500; }
    input { grid-column: 1 / -1; width: 100%; height: 26px; margin: 0; accent-color: var(--pri); cursor: pointer; }
    @media (max-width: 1023px) { .orb { right: -8%; } }
    @media (max-width: 767px) { .orb { width: 70%; right: -11%; top: -4%; } input { height: 30px; } }
    @media (prefers-reduced-motion: reduce) { circle + circle { transition: none; } }
  `,
  template: `
    <div class="mk-orb float orb" aria-hidden="true"></div>
    <section class="lg panel" aria-labelledby="hd">
      <div class="top">
        <div class="dial">
          <svg viewBox="0 0 120 120" aria-hidden="true">
            <circle cx="60" cy="60" r="52" pathLength="100" stroke-dasharray="75 100" />
            <circle cx="60" cy="60" r="52" pathLength="100" stroke-dasharray="75 100" [attr.stroke-dashoffset]="75 - r().score * 0.75" />
          </svg>
          <span class="n num" aria-hidden="true">{{ r().score }}</span>
        </div>
        <div class="what">
          <h2 id="hd" style="font-size:15px;letter-spacing:0;font-family:var(--font);font-weight:600">Project health score</h2>
          <span class="band" role="status">{{ r().band }}<span class="sr-only">, {{ r().score }} out of 100</span></span>
          <span class="mut small">Every project starts at 100. Move a slider to see what costs points.</span>
        </div>
      </div>
      <div class="rows">
        @for (row of rows; track row.key) {
          <label>
            <span>{{ row.label }}: <b class="num">{{ values()[row.key] }}{{ row.unit }}</b></span>
            <span class="cost num" [class.none]="!r().off[row.key]">{{ r().off[row.key] ? '−' + r().off[row.key] : 'no cost' }}</span>
            <input type="range" min="0" [max]="row.max" [value]="values()[row.key]" (input)="set(row.key, $any($event.target).value)" />
          </label>
        }
      </div>
    </section>
  `,
})
export class HealthDemo {
  /** The four inputs of the real score. */
  protected readonly rows: { key: keyof HealthInputs; label: string; unit: string; max: number }[] = [
    { key: 'blocked', label: 'Tickets blocked over 3 days', unit: '', max: 6 },
    { key: 'reopened', label: 'Tickets reopened', unit: '%', max: 50 },
    { key: 'scope', label: 'Scope added mid-sprint', unit: '%', max: 70 },
    { key: 'behind', label: 'Behind the burndown', unit: '%', max: 50 },
  ];
  /** Current inputs (example numbers). */
  protected readonly values = signal<HealthInputs>({ blocked: 1, reopened: 10, scope: 22, behind: 8 });
  /** The score for them. */
  protected readonly r = computed(() => healthScore(this.values()));
  /** Status colour. */
  protected readonly tone = computed(() => ({ Healthy: 'var(--ok)', 'At risk': 'var(--risk)', 'Off track': 'var(--block)' })[this.r().band]);

  /**
   * Changes one input.
   * @param key Which input.
   * @param value Slider value.
   */
  protected set(key: keyof HealthInputs, value: string): void {
    this.values.update((v) => ({ ...v, [key]: Number(value) }));
  }
}
