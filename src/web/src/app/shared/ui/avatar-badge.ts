import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { Tone } from './card';

/**
 * Up to two initials, as the avatar shows them.
 * @param name Display name.
 */
export function initials(name: string): string {
  return name
    .split(/\s+/)
    .filter((w) => /^[\p{L}\p{N}]/u.test(w))
    .slice(0, 2)
    .map((w) => w[0].toUpperCase())
    .join('');
}

@Component({
  selector: 'app-avatar',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'avatar', role: 'img', '[attr.aria-label]': 'name()', '[style.--size.px]': 'size()' },
  template: '{{ initials() }}',
})
export class Avatar {
  /** Person's name (shown as initials; also the accessible label). */
  readonly name = input.required<string>();
  /** Diameter in px. */
  readonly size = input(36);
  /** Initials shown in the circle. */
  protected readonly initials = computed(() => initials(this.name()));
}

@Component({
  selector: 'app-badge',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'badge', '[style.--tc]': "tone() ? 'var(--' + tone() + ')' : null" },
  template: '<ng-content />',
})
export class Badge {
  /** Status colour token, e.g. "ok"; none = neutral. */
  readonly tone = input<Tone>();
}
