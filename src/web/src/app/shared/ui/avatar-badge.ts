import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { Tone } from './card';

@Component({
  selector: 'app-avatar',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'avatar', role: 'img', '[attr.aria-label]': 'name()', '[style.--size.px]': 'size()' },
  template: '{{ initials() }}',
})
export class Avatar {
  readonly name = input.required<string>();
  readonly size = input(36);
  protected readonly initials = computed(() =>
    this.name()
      .split(/\s+/)
      .filter(Boolean)
      .slice(0, 2)
      .map((w) => w[0].toUpperCase())
      .join(''),
  );
}

@Component({
  selector: 'app-badge',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'badge', '[style.--tc]': "tone() ? 'var(--' + tone() + ')' : null" },
  template: '<ng-content />',
})
export class Badge {
  readonly tone = input<Tone>();
}
