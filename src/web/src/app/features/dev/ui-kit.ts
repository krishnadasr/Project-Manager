import { DialogRef } from '@angular/cdk/dialog';
import { CdkMenu, CdkMenuItem, CdkMenuTrigger } from '@angular/cdk/menu';
import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { Avatar, Badge } from '../../shared/ui/avatar-badge';
import { Button, Field } from '../../shared/ui/button';
import { Card } from '../../shared/ui/card';
import { Icon } from '../../shared/ui/icon';
import { Overlays } from '../../shared/ui/overlays';
import { Toasts } from '../../shared/ui/toast';

@Component({
  selector: 'app-demo-overlay',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Button],
  template: `
    <h2 style="margin-bottom:12px">Overlay</h2>
    <p class="mut">Escape or the button closes it. Focus is trapped inside.</p>
    <button appButton="primary" type="button" (click)="ref.close()">Close</button>
  `,
})
class DemoOverlay {
  /** This demo dialog, to close it. */
  protected readonly ref = inject(DialogRef);
}

/** Dev-only gallery of the shared UI kit, for the Task 1 review in light, dark and 390 px. */
@Component({
  selector: 'app-ui-kit',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Avatar, Badge, Button, Field, Card, Icon, CdkMenu, CdkMenuItem, CdkMenuTrigger],
  styles: `
    :host { display: flex; flex-direction: column; gap: 18px; }
    .row { display: flex; flex-wrap: wrap; gap: 12px; align-items: center; }
    .grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(220px, 1fr)); gap: 12px; }
    .form { display: grid; grid-template-columns: repeat(auto-fill, minmax(220px, 1fr)); gap: 12px; }
  `,
  template: `
    <h1>UI kit</h1>

    <section class="row" aria-label="Buttons">
      <button appButton type="button">Default</button>
      <button appButton="primary" type="button"><app-icon name="plus" [size]="16" />Primary</button>
      <button appButton="icon" type="button" aria-label="Edit"><app-icon name="edit" /></button>
      <button appButton="danger" type="button">Archive</button>
      <button appButton type="button" disabled>Disabled</button>
    </section>

    <section class="grid" aria-label="Cards">
      <app-card><h2>Card</h2><span class="mut">Rim light, sheen, spotlight</span></app-card>
      <app-card tint="block"><h2>Blocked</h2><b class="num" style="font-size:28px;color:var(--block)">3</b></app-card>
      <app-card tint="ok"><h2>On track</h2><b class="num" style="font-size:28px;color:var(--ok)">2</b></app-card>
      <app-card [clear]="true"><h2>Project health (clear glass)</h2></app-card>
    </section>

    <section class="form" aria-label="Fields">
      <label class="label">Title <input appField placeholder="Short summary" /></label>
      <label class="label">Priority
        <select appField><option>High</option><option>Medium</option><option>Low</option></select>
      </label>
      <label class="label">Invalid <input appField aria-invalid="true" value="!!" /><span class="error">Use letters only</span></label>
    </section>

    <section class="row" aria-label="Badges and avatars">
      <app-badge tone="ok">Done</app-badge>
      <app-badge tone="risk">At risk</app-badge>
      <app-badge tone="block">Blocked</app-badge>
      <app-badge tone="pri">In review</app-badge>
      <app-avatar name="Kim Day" />
      <app-avatar name="Ann Lee" [size]="28" />
    </section>

    <section class="row" aria-label="Overlays">
      <button appButton type="button" [cdkMenuTriggerFor]="menu">Menu <app-icon name="chevronDown" [size]="16" /></button>
      <ng-template #menu>
        <div cdkMenu class="menu">
          <button cdkMenuItem class="menu-item" type="button"><app-icon name="edit" [size]="16" />Edit</button>
          <button cdkMenuItem class="menu-item" type="button"><app-icon name="workflow" [size]="16" />Workflow</button>
          <button cdkMenuItem class="menu-item danger" type="button"><app-icon name="archive" [size]="16" />Archive project</button>
        </div>
      </ng-template>
      <button appButton type="button" (click)="overlays.openDialog(demo, null, 'Demo dialog')">Dialog</button>
      <button appButton type="button" (click)="overlays.openSidePanel(demo, null, 'Demo side panel')">Side panel</button>
      <button appButton type="button" (click)="toasts.show('Saved.')">Toast</button>
    </section>
  `,
})
export class UiKit {
  /** Opens dialogs and side panels. */
  protected readonly overlays = inject(Overlays);
  /** Shows toast messages. */
  protected readonly toasts = inject(Toasts);
  /** Demo dialog component. */
  protected readonly demo = DemoOverlay;
}
