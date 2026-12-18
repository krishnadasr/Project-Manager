import { ChangeDetectionStrategy, Component, signal } from '@angular/core';
import { Icon } from '../ui/icon';

interface PulseItem {
  label: string;
  count: number;
  tone: string;
}

const KEY = 'pm.pulse.collapsed';

/** Collapsible Pulse strip under the top bar. */
@Component({
  selector: 'app-pulse-strip',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Icon],
  styles: `
    .strip { display: flex; align-items: center; gap: 8px; padding: 6px 6px 6px 14px; border-radius: 18px; overflow-x: auto; }
    .title { font-size: 12px; letter-spacing: 0.06em; text-transform: uppercase; color: var(--sand-ink); }
    .grow { flex-grow: 1; }
    .pill { flex: none; }
  `,
  template: `
    <div class="strip glass" role="region" aria-label="Pulse">
      <b class="title">Pulse</b>
      @if (!collapsed()) {
        @for (p of items; track p.label) {
          <a href="#" class="pill"><span class="dot" [style.background]="'var(--' + p.tone + ')'"></span>{{ p.label }} <b class="num">{{ p.count }}</b></a>
        }
      }
      <div class="grow"></div>
      <button
        type="button"
        class="wbtn"
        [attr.aria-label]="collapsed() ? 'Expand Pulse strip' : 'Collapse Pulse strip'"
        [attr.aria-expanded]="!collapsed()"
        (click)="toggle()"
      >
        <app-icon [name]="collapsed() ? 'chevronDown' : 'chevronUp'" [size]="16" />
      </button>
    </div>
  `,
})
export class PulseStrip {
  // shortcut: placeholder numbers until the Dashboard module feeds real counts (Week 2).
  protected readonly items: PulseItem[] = [
    { label: 'Projects at risk', count: 1, tone: 'risk' },
    { label: 'Blocked', count: 3, tone: 'block' },
    { label: 'Overdue', count: 2, tone: 'late' },
    { label: 'Due today', count: 5, tone: 'pri' },
    { label: 'On track', count: 2, tone: 'ok' },
  ];
  protected readonly collapsed = signal(localStorage.getItem(KEY) === '1');

  protected toggle(): void {
    this.collapsed.update((c) => !c);
    localStorage.setItem(KEY, this.collapsed() ? '1' : '0');
  }
}
