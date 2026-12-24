import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Feed } from '../../shared/feed';
import { ProjectsApi } from './projects.api';

/** Project → Activity (FR-7.5): everything that happened in the project. */
@Component({
  selector: 'app-project-activity',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Feed, RouterLink],
  template: `
    <div class="mut small"><a routerLink="/app/projects">Projects</a> / <a [routerLink]="['/app/projects', id()]">{{ name() || 'Project' }}</a></div>
    <div class="page-head"><h1 class="grow">Activity</h1></div>
    <section class="box" style="padding:16px;max-width:860px" aria-label="Project activity"><app-feed [source]="source()" /></section>
  `,
})
export class ProjectActivity {
  /** Project id (route param). */
  readonly id = input.required<string>();
  private readonly api = inject(ProjectsApi);
  protected readonly name = signal('');
  protected readonly source = computed(() => `/api/projects/${this.id()}/feed`);

  /** Reads the project's name for the breadcrumb. */
  constructor() {
    effect(() => void this.api.get(this.id()).then((p) => this.name.set(p.name), () => undefined));
  }
}
