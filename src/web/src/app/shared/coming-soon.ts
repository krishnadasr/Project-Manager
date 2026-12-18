import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { Card } from './ui/card';

/** Placeholder page for areas not built yet. Route data `title` and `when` fill it in. */
@Component({
  selector: 'app-coming-soon',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Card],
  template: `
    <h1>{{ title() }}</h1>
    <app-card style="margin-top:18px;max-width:560px">
      <p class="mut" style="margin:0">Coming {{ when() }}.</p>
    </app-card>
  `,
})
export class ComingSoon {
  /** Page name. */
  readonly title = input('');
  /** When it arrives. */
  readonly when = input('soon');
}
