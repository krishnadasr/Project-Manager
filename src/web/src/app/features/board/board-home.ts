import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Button } from '../../shared/ui/button';
import { ProjectsApi } from '../projects/projects.api';
import { LAST_PROJECT_KEY } from './project-board';

/** Nav "Board", "Backlog" and "Drive": opens that page of the last project you looked at (else your first project). Route data `page` = "", "backlog", "drive" or "milestones". */
@Component({
  selector: 'app-board-home',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, Button],
  template: `
    @if (empty()) {
      <div class="page-head"><h1>{{ title }}</h1></div>
      <section class="box stack" style="padding:20px">
        <b>No projects yet.</b>
        <div class="mut">{{ blurb }} Create or join a project first.</div>
        <a appButton="primary" routerLink="/app/projects" style="align-self:start">Go to projects</a>
      </section>
    } @else {
      <div class="mut">Loading…</div>
    }
  `,
})
export class BoardHome {
  /** True when there is no project to open. */
  protected readonly empty = signal(false);
  /** Router, for navigation. */
  private readonly router = inject(Router);
  /** Sub-page of the project to open ("" = board). */
  private readonly page: string = inject(ActivatedRoute).snapshot.data['page'] ?? '';
  /** Page title for the empty state. */
  protected readonly title =
    this.page === 'backlog' ? 'Backlog and sprints' : this.page === 'drive' ? 'Drive' : this.page === 'milestones' ? 'Milestones and releases' : this.page === 'qa' ? 'QA' : this.page === 'standup' ? 'Standup' : 'Board';
  /** One line on what the page is for. */
  protected readonly blurb =
    this.page === 'backlog'
      ? 'The backlog plans a project’s sprints.'
      : this.page === 'drive'
        ? 'The Drive holds a project’s files.'
        : this.page === 'milestones'
          ? 'Milestones and releases group a project’s tickets toward a date.'
          : this.page === 'qa'
            ? 'QA holds a project’s test cases and runs.'
            : this.page === 'standup'
              ? 'Standup shows a project’s daily updates.'
              : 'A board shows a project’s tickets by status.';

  /** Opens the last-used project's board, else the first; shows the empty state if none. */
  constructor() {
    void inject(ProjectsApi)
      .list()
      .then((projects) => {
        const last = localStorage.getItem(LAST_PROJECT_KEY);
        const target = projects.find((p) => p.id === last) ?? projects[0];
        if (target) void this.router.navigate(['/app/projects', target.id, ...(this.page ? [this.page] : [])], { replaceUrl: true });
        else this.empty.set(true);
      });
  }
}
