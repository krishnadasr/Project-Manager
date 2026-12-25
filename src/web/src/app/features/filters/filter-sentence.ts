import { CdkMenu, CdkMenuItem, CdkMenuTrigger } from '@angular/cdk/menu';
import { ChangeDetectionStrategy, Component, computed, input, linkedSignal, model } from '@angular/core';
import { Icon } from '../../shared/ui/icon';
import { MultiSelect, Option } from '../../shared/ui/multi-select';
import { TicketFilter } from '../board/ticket-filter';
import { fieldFilters } from '../tickets/custom-fields';
import { PRIORITIES } from '../tickets/tickets.api';
import { CATEGORY_WORDS, FilterOptions, TYPE_WORDS } from './filters.api';

/** Conditions behind "Add a condition". `off` is the value of a condition that is not used. */
const EXTRAS: { key: keyof TicketFilter; label: string; off: unknown }[] = [
  { key: 'priority', label: 'Priority', off: '' },
  { key: 'label', label: 'Label', off: [] },
  { key: 'sprint', label: 'Sprint', off: 'all' },
  { key: 'milestone', label: 'Milestone', off: '' },
  { key: 'field', label: 'Custom field', off: '' },
  { key: 'dueFrom', label: 'Due from', off: '' },
  { key: 'dueTo', label: 'Due by', off: '' },
  { key: 'q', label: 'Text in the title', off: '' },
  { key: 'blocked', label: 'Blocked', off: false },
  { key: 'pr', label: 'Open pull request', off: false },
];

/** A filter as one sentence: every picked word is a control. "Show bugs in Mobile app assigned to Sam …" */
@Component({
  selector: 'app-filter-sentence',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CdkMenu, CdkMenuItem, CdkMenuTrigger, Icon, MultiSelect],
  styles: `
    :host { display: block; font-size: 19px; line-height: 2.05; letter-spacing: -0.01em; color: var(--mut); }
    .part { white-space: normal; }
    .part .wbtn { vertical-align: middle; }
    app-multi-select { display: inline; font-size: inherit; }
    .add { margin-left: 4px; font-size: 13px; vertical-align: middle; border-bottom-color: transparent; border-radius: var(--radius-pill); padding: 5px 12px; line-height: 1.4; display: inline-flex; align-items: center; gap: 6px; }
    .text { width: 9em; }
    @media (max-width: 767px) { :host { font-size: 17px; } }
  `,
  template: `
    @let v = f();
    Show
    <app-multi-select [phrase]="true" join=" or " label="Ticket types" empty="all tickets" [options]="types" [value]="v.type" (valueChange)="set({ type: $event })" />
    in
    <app-multi-select [phrase]="true" join=" and " label="Projects" empty="pick a project" [options]="projects()" [value]="projectIds()" (valueChange)="setProjects($event)" />
    assigned to
    <app-multi-select [phrase]="true" join=" or " label="Assigned to" empty="anyone" [options]="people()" [value]="v.assignee" (valueChange)="set({ assignee: $event })" />
    that are
    <app-multi-select [phrase]="true" join=" or " label="Status" empty="in any status" [options]="statuses()" [value]="v.status" (valueChange)="set({ status: $event })" />
    @for (e of used(); track e.key) {
      <span class="part">
        @switch (e.key) {
          @case ('priority') {
            with priority
            <select class="phrase" aria-label="Priority" (change)="set({ priority: $any($event.target).value })">
              <option value="" [selected]="!v.priority">any</option>
              @for (p of priorities; track p) { <option [value]="p" [selected]="p === v.priority">{{ p }}</option> }
            </select>
          }
          @case ('label') {
            labelled
            <app-multi-select [phrase]="true" join=" or " label="Labels" empty="anything" [options]="labels()" [value]="v.label" (valueChange)="set({ label: $event })" />
          }
          @case ('sprint') {
            in
            <select class="phrase" aria-label="Sprint" (change)="set({ sprint: $any($event.target).value })">
              <option value="all" [selected]="v.sprint === 'all'">any sprint</option>
              <option value="active" [selected]="v.sprint === 'active' || !v.sprint">the active sprint</option>
              <option value="none" [selected]="v.sprint === 'none'">the backlog</option>
              @for (s of options()?.sprints ?? []; track s.id) { <option [value]="s.id" [selected]="s.id === v.sprint">{{ s.name }}</option> }
            </select>
          }
          @case ('milestone') {
            for
            <select class="phrase" aria-label="Milestone" (change)="set({ milestone: $any($event.target).value })">
              <option value="" [selected]="!v.milestone">any milestone</option>
              <option value="none" [selected]="v.milestone === 'none'">no milestone</option>
              @for (m of options()?.milestones ?? []; track m.id) { <option [value]="m.id" [selected]="m.id === v.milestone">{{ m.name }}</option> }
            </select>
          }
          @case ('field') {
            where
            <select class="phrase" aria-label="Custom field" (change)="set({ field: $any($event.target).value })">
              <option value="" [selected]="!v.field">any field value</option>
              @for (c of fields(); track c.value) { <option [value]="c.value" [selected]="c.value === v.field">{{ c.label }}</option> }
            </select>
          }
          @case ('dueFrom') { due from <input class="phrase" type="date" aria-label="Due from" [value]="v.dueFrom" (change)="set({ dueFrom: $any($event.target).value })" /> }
          @case ('dueTo') { due by <input class="phrase" type="date" aria-label="Due by" [value]="v.dueTo" (change)="set({ dueTo: $any($event.target).value })" /> }
          @case ('q') { matching <input class="phrase text" aria-label="Text in the title" placeholder="any text" maxlength="100" [value]="v.q" (input)="set({ q: $any($event.target).value })" /> }
          @case ('blocked') { that are <span class="phrase" style="cursor:default">blocked</span> }
          @case ('pr') { with <span class="phrase" style="cursor:default">an open pull request</span> }
        }
        <button type="button" class="wbtn" [attr.aria-label]="'Remove condition: ' + e.label" (click)="drop(e)"><app-icon name="close" [size]="14" /></button>
      </span>
    }
    @if (unused().length) {
      <button type="button" class="phrase add" [cdkMenuTriggerFor]="more"><app-icon name="plus" [size]="14" />Add a condition</button>
      <ng-template #more>
        <div cdkMenu class="menu">
          @for (e of unused(); track e.key) { <button cdkMenuItem type="button" class="menu-item" (click)="use(e)">{{ e.label }}</button> }
        </div>
      </ng-template>
    }
  `,
})
export class FilterSentence {
  /** The filter. */
  readonly f = model.required<TicketFilter>();
  /** Projects it covers. */
  readonly projectIds = model.required<string[]>();
  /** Projects to pick from. */
  readonly projects = input.required<readonly Option[]>();
  /** What to pick from in those projects; null while loading. */
  readonly options = input<FilterOptions | null>(null);

  protected readonly types = TYPE_WORDS;
  protected readonly priorities = PRIORITIES;
  /** The filter as this component last set it; any other one (Undo, another filter) starts without empty conditions. */
  private last?: TicketFilter;
  /** Conditions added here that have no value yet. */
  private readonly added = linkedSignal<TicketFilter, ReadonlySet<string>>({ source: this.f, computation: (f, before) => (before && f === this.last ? before.value : new Set()) });
  /** Conditions in the sentence. */
  protected readonly used = computed(() => EXTRAS.filter((e) => this.added().has(e.key) || String(this.f()[e.key]) !== String(e.off)));
  /** Conditions that can still be added. */
  protected readonly unused = computed(() => EXTRAS.filter((e) => !this.used().includes(e) && (e.key !== 'field' || this.fields().length > 0)));

  protected readonly people = computed<Option[]>(() => [
    { value: 'me', label: 'whoever opens it' }, { value: 'none', label: 'nobody' }, ...(this.options()?.people ?? []).map((p) => ({ value: p.userId, label: p.name })),
  ]);
  /** One project: its own statuses. Several: the three categories every project has. */
  protected readonly statuses = computed<Option[]>(() => {
    const picked = this.f().status;
    const own = (this.options()?.statuses ?? []).filter((s) => this.projectIds().length === 1 || picked.includes(s.id)).map((s) => ({ value: s.id, label: s.name }));
    const groups = Object.entries(CATEGORY_WORDS).filter(([c]) => this.projectIds().length !== 1 || picked.includes(c)).map(([value, label]) => ({ value, label }));
    return [...groups, ...own];
  });
  protected readonly labels = computed<Option[]>(() => [...new Set([...(this.options()?.labels ?? []), ...this.f().label])].map((l) => ({ value: l, label: l })));
  protected readonly fields = computed(() => fieldFilters(this.options()?.fields ?? [], this.options()?.people ?? []));

  /**
   * Changes part of the filter.
   * @param change The changed keys.
   */
  protected set(change: Partial<TicketFilter>): void {
    this.last = { ...this.f(), ...change };
    this.f.set(this.last);
  }

  /**
   * Changes the projects; the last one stays, a filter needs one.
   * @param ids The projects.
   */
  protected setProjects(ids: string[]): void {
    this.projectIds.set(ids.length ? ids : [...this.projectIds()]);
  }

  /**
   * Puts a condition in the sentence.
   * @param e The condition.
   */
  protected use(e: (typeof EXTRAS)[number]): void {
    if (e.off === false) this.set({ [e.key]: true });
    else if (e.key === 'sprint') this.set({ sprint: 'active' });
    else this.added.update((s) => new Set(s).add(e.key));
  }

  /**
   * Takes a condition out.
   * @param e The condition.
   */
  protected drop(e: (typeof EXTRAS)[number]): void {
    this.added.update((s) => new Set([...s].filter((k) => k !== e.key)));
    this.set({ [e.key]: e.off });
  }
}
