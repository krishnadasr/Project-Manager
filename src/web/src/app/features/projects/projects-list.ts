import { CdkMenu, CdkMenuItem, CdkMenuTrigger } from '@angular/cdk/menu';
import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { problem } from '../../core/api/api';
import { AuthService } from '../../core/auth/auth.service';
import { Avatar, Badge } from '../../shared/ui/avatar-badge';
import { Button, Field } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { Overlays } from '../../shared/ui/overlays';
import { Toasts } from '../../shared/ui/toast';
import { TicketsApi } from '../tickets/tickets.api';
import { ArchiveDialog } from './archive-dialog';
import { ProjectRow, ProjectsApi } from './projects.api';

/** Canvas Projects (FR-3.1, FR-3.3). */
@Component({
  selector: 'app-projects-list',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, CdkMenu, CdkMenuItem, CdkMenuTrigger, Avatar, Badge, Button, Field, Icon],
  styles: `
    .name { display: flex; align-items: center; gap: 8px; font-weight: 600; }
    .lead { display: inline-flex; align-items: center; gap: 8px; vertical-align: middle; }
    .actions { display: flex; gap: 4px; justify-content: flex-end; }
    .starred { color: var(--sand-ink); }
    .filter { width: 220px; }
    @media (max-width: 767px) { .filter { width: 100%; } .actions { justify-content: flex-start; } }
  `,
  template: `
    <div class="page-head">
      <h1>Projects</h1>
      <input appField class="filter" type="search" aria-label="Filter projects" placeholder="Filter projects" [value]="filter()" (input)="filter.set($any($event.target).value)" />
      <button appButton type="button" [attr.aria-pressed]="archived()" (click)="toggleArchived()">{{ archived() ? 'Show active' : 'Show archived' }}</button>
      @if (auth.can('project.create')) {
        <a appButton="primary" routerLink="/app/projects/new"><app-icon name="plus" [size]="16" />New project</a>
      }
    </div>

    <section class="box" style="overflow:hidden">
      @if (!loaded()) {
        <div class="mut" style="padding:16px">Loading projects…</div>
      } @else if (rows().length === 0) {
        <div class="stack" style="padding:20px">
          <b>{{ archived() ? 'No archived projects.' : filter() ? 'No project matches.' : 'No projects yet.' }}</b>
          @if (!archived() && !filter() && auth.can('project.create')) {
            <div class="mut">Create your first project from a template.</div>
            <a appButton="primary" routerLink="/app/projects/new" style="align-self:start">New project</a>
          }
        </div>
      } @else {
        <table class="table">
          <thead>
            <tr><th>Project</th><th>Lead</th><th>Members</th><th>Open tickets</th><th><span class="sr-only">Actions</span></th></tr>
          </thead>
          <tbody>
            @for (p of rows(); track p.id) {
              <tr>
                <td>
                  <a class="name" [routerLink]="['/app/projects', p.id]">
                    @if (p.starred) {
                      <app-icon name="star" [size]="14" class="starred" />
                    }
                    {{ p.name }}
                  </a>
                  @if (p.isSample) { <app-badge tone="watch">Sample</app-badge> }
                  <div class="mut small">Key {{ p.key }}</div>
                </td>
                <td data-label="Lead">
                  @if (p.leadName) {
                    <span class="lead"><app-avatar [name]="p.leadName" [size]="24" />{{ p.leadName }}</span>
                  } @else {
                    <span class="mut">—</span>
                  }
                </td>
                <td class="mut num" data-label="Members">{{ p.members }}</td>
                <td class="mut num" data-label="Open tickets">{{ openCounts()[p.id] ?? 0 }}</td>
                <td>
                  <div class="actions">
                    @if (p.archivedAt) {
                      @if (p.permissions.includes('project.archive')) {
                        <button appButton="flat" type="button" (click)="restore(p)">Restore</button>
                      }
                    } @else {
                      @if (p.permissions.includes('project.settings.edit')) {
                        <a appButton="icon" [routerLink]="['/app/projects', p.id, 'settings', 'general']" aria-label="Edit project details" title="Edit details">
                          <app-icon name="edit" [size]="16" />
                        </a>
                      }
                      <button appButton="icon" type="button" aria-label="More project actions" [cdkMenuTriggerFor]="menu">
                        <app-icon name="dots" [size]="16" />
                      </button>
                      <ng-template #menu>
                        <div cdkMenu class="menu" aria-label="Project actions" style="min-width:230px">
                          @if (p.permissions.includes('project.settings.edit')) {
                            <a cdkMenuItem class="menu-item" [routerLink]="['/app/projects', p.id, 'settings', 'general']"><app-icon name="edit" [size]="16" />Edit details</a>
                          }
                          <a cdkMenuItem class="menu-item" [routerLink]="['/app/projects', p.id, 'settings', 'members']"><app-icon name="workload" [size]="16" />Members and roles</a>
                          @if (p.permissions.includes('project.settings.edit')) {
                            <a cdkMenuItem class="menu-item" [routerLink]="['/app/projects', p.id, 'settings', 'workflow']"><app-icon name="workflow" [size]="16" />Workflow</a>
                          }
                          <a cdkMenuItem class="menu-item" [routerLink]="['/app/projects', p.id, 'settings', 'general']"><app-icon name="settings" [size]="16" />All settings</a>
                          <button cdkMenuItem class="menu-item" type="button" (click)="star(p)"><app-icon name="star" [size]="16" />{{ p.starred ? 'Unstar' : 'Star' }}</button>
                          @if (p.permissions.includes('project.archive')) {
                            <button cdkMenuItem class="menu-item" type="button" style="color:var(--block)" (click)="archive(p)">
                              <app-icon name="archive" [size]="16" />Archive project
                            </button>
                          }
                        </div>
                      </ng-template>
                    }
                  </div>
                </td>
              </tr>
            }
          </tbody>
        </table>
      }
    </section>
  `,
})
export class ProjectsList implements OnInit {
  /** Signed-in user and auth calls. */
  protected readonly auth = inject(AuthService);
  /** Projects API client. */
  private readonly api = inject(ProjectsApi);
  /** Tickets API client. */
  private readonly ticketsApi = inject(TicketsApi);
  /** Opens dialogs and side panels. */
  private readonly overlays = inject(Overlays);
  /** Shows toast messages. */
  private readonly toasts = inject(Toasts);
  /** Every loaded project. */
  private readonly all = signal<ProjectRow[]>([]);
  /** True once the first load has finished. */
  protected readonly loaded = signal(false);
  /** True to show archived projects. */
  protected readonly archived = signal(false);
  /** Search text (name or key). */
  protected readonly filter = signal('');
  /** Open tickets per project id. */
  protected readonly openCounts = signal<Record<string, number>>({});
  /** Projects that match the search. */
  protected readonly rows = computed(() => {
    const f = this.filter().trim().toLowerCase();
    return f ? this.all().filter((p) => p.name.toLowerCase().includes(f) || p.key.toLowerCase().includes(f)) : this.all();
  });

  /** Loads the list. */
  ngOnInit(): Promise<void> {
    return this.load();
  }

  /** Switches between live and archived projects. */
  protected toggleArchived(): Promise<void> {
    this.archived.update((a) => !a);
    return this.load();
  }

  /**
   * Stars or unstars a project.
   * @param p The project row.
   */
  protected async star(p: ProjectRow): Promise<void> {
    await this.api.star(p.id, !p.starred);
    await this.load();
  }

  /**
   * Opens the Archive dialog; reloads after.
   * @param p The project row.
   */
  protected archive(p: ProjectRow): void {
    this.overlays
      .openDialog<boolean, object, ArchiveDialog>(ArchiveDialog, { id: p.id, key: p.key, name: p.name }, 'Archive project')
      .closed.subscribe(async (done) => {
        if (done) {
          this.toasts.show(`${p.name} archived. Restore it from Show archived.`);
          await this.load();
        }
      });
  }

  /**
   * Restores an archived project.
   * @param p The project row.
   */
  protected async restore(p: ProjectRow): Promise<void> {
    try {
      await this.api.restore(p.id);
      this.toasts.show(`${p.name} restored.`);
      await this.load();
    } catch (e) {
      this.toasts.show(problem(e).title);
    }
  }

  /** Loads projects and their open ticket counts. */
  private async load(): Promise<void> {
    const rows = await this.api.list(this.archived());
    this.all.set(rows);
    this.loaded.set(true);
    if (rows.length) this.openCounts.set(await this.ticketsApi.openCounts(rows.map((p) => p.id)));
  }
}
