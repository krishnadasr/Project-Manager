import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { Router } from '@angular/router';
import { problem } from '../../core/api/api';
import { Badge } from '../../shared/ui/avatar-badge';
import { Button } from '../../shared/ui/button';
import { Toasts } from '../../shared/ui/toast';
import { SetupApi } from './setup.api';

/** Marks the sample project on its own pages and deletes it in one click (FR-13.3). */
@Component({
  selector: 'app-sample-banner',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Badge, Button],
  template: `
    <div class="notice row-wrap" role="note" style="margin-bottom:14px">
      <app-badge tone="watch">Sample</app-badge>
      <span class="grow">Demo data to look around in. It takes no seat on your plan and stays out of your organization's numbers once you have a real project.</span>
      @if (canDelete()) { <button appButton type="button" [disabled]="busy()" (click)="remove()">Delete sample project</button> }
    </div>
  `,
})
export class SampleBanner {
  /** The sample project. */
  readonly projectId = input.required<string>();
  /** The reader may delete it. */
  readonly canDelete = input(false);
  private readonly api = inject(SetupApi);
  private readonly router = inject(Router);
  private readonly toasts = inject(Toasts);
  protected readonly busy = signal(false);

  /** Deletes the sample and leaves the page. */
  protected async remove(): Promise<void> {
    this.busy.set(true);
    try {
      await this.api.deleteSample(this.projectId());
      this.toasts.show('Sample project deleted');
      await this.router.navigateByUrl('/app/projects');
    } catch (e) {
      this.toasts.show(problem(e).title);
    } finally {
      this.busy.set(false);
    }
  }
}
