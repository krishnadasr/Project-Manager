import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { Button } from '../../shared/ui/button';
import { ProjectsApi } from '../projects/projects.api';
import { LAST_PROJECT_KEY } from './project-board';

/** Nav "Board": opens the board of the last project you looked at (else your first project). */
@Component({
  selector: 'app-board-home',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, Button],
  template: `
    @if (empty()) {
      <div class="page-head"><h1>Board</h1></div>
      <section class="box stack" style="padding:20px">
        <b>No projects yet.</b>
        <div class="mut">A board shows a project's tickets by status. Create or join a project first.</div>
        <a appButton="primary" routerLink="/projects" style="align-self:start">Go to projects</a>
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

  /** Opens the last-used project's board, else the first; shows the empty state if none. */
  constructor() {
    void inject(ProjectsApi)
      .list()
      .then((projects) => {
        const last = localStorage.getItem(LAST_PROJECT_KEY);
        const target = projects.find((p) => p.id === last) ?? projects[0];
        if (target) void this.router.navigate(['/projects', target.id], { replaceUrl: true });
        else this.empty.set(true);
      });
  }
}
