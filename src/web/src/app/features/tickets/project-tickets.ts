import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { problem } from '../../core/api/api';
import { Avatar, Badge } from '../../shared/ui/avatar-badge';
import { Button } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { Overlays } from '../../shared/ui/overlays';
import { Project, ProjectsApi } from '../projects/projects.api';
import { CreateTicket, CreateTicketData } from './create-ticket';
import { TicketPanel } from './ticket-panel';
import { Person, TicketRow, TicketsApi, typeLabel } from './tickets.api';

/**
 * Project page: its tickets as a simple list. Rows open the ticket side panel.
 * shortcut: a plain list until Board and List views arrive in Week 2.
 */
@Component({
  selector: 'app-project-tickets',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, Avatar, Badge, Button, Icon],
  styles: `
    .row { cursor: pointer; }
    .row:hover td { background: var(--pri-soft); }
    .who { display: flex; align-items: center; gap: 6px; }
    .title-btn { all: unset; cursor: pointer; font-weight: 600; }
    .title-btn:focus-visible { outline: 2px solid var(--pri); outline-offset: 2px; border-radius: 4px; }
  `,
  template: `
    @if (project(); as p) {
      <div class="mut small"><a routerLink="/projects">Projects</a> /</div>
      <div class="page-head">
        <h1>{{ p.name }} <span class="mut small num">{{ p.key }}</span></h1>
        @if (p.archivedAt) {
          <app-badge tone="late">Archived · read-only</app-badge>
        }
        <a appButton [routerLink]="['/projects', p.id, 'settings', 'general']"><app-icon name="settings" [size]="16" />Settings</a>
        @if (p.permissions.includes('ticket.create')) {
          <button appButton="primary" type="button" (click)="newTicket()"><app-icon name="plus" [size]="16" />New ticket</button>
        }
      </div>
      <section class="box" style="overflow:hidden">
        @if (tickets().length === 0) {
          <div class="stack" style="padding:20px">
            <b>No tickets yet.</b>
            <div class="mut">Create the first one to get started.</div>
          </div>
        } @else {
          <table class="table">
            <thead><tr><th>Key</th><th>Title</th><th>Type</th><th>Status</th><th>Assignee</th><th>Priority</th></tr></thead>
            <tbody>
              @for (t of tickets(); track t.id) {
                <tr class="row" (click)="open(t)">
                  <td class="mut num">{{ t.key }}</td>
                  <td><button type="button" class="title-btn" (click)="$event.stopPropagation(); open(t)">{{ t.title }}</button></td>
                  <td class="mut" data-label="Type">{{ typeLabel(t.type) }}</td>
                  <td data-label="Status"><app-badge [tone]="tone(t.statusId)">{{ statusName(t.statusId) }}</app-badge></td>
                  <td data-label="Assignee">
                    @if (person(t.assigneeUserId); as a) {
                      <span class="who"><app-avatar [name]="a" [size]="22" />{{ a }}</span>
                    } @else {
                      <span class="mut">Unassigned</span>
                    }
                  </td>
                  <td class="mut" data-label="Priority">{{ t.priority }}</td>
                </tr>
              }
            </tbody>
          </table>
        }
      </section>
      <div class="later" style="margin-top:12px">Board, list filters and sprints arrive next week.</div>
    } @else if (error()) {
      <div class="alert" role="alert">{{ error() }}</div>
    } @else {
      <div class="mut">Loading…</div>
    }
  `,
})
export class ProjectTickets {
  readonly id = input.required<string>();
  private readonly projectsApi = inject(ProjectsApi);
  private readonly api = inject(TicketsApi);
  private readonly overlays = inject(Overlays);
  protected readonly typeLabel = typeLabel;
  protected readonly project = signal<Project | null>(null);
  protected readonly tickets = signal<TicketRow[]>([]);
  protected readonly people = signal<Person[]>([]);
  protected readonly error = signal<string | null>(null);
  private readonly names = computed(() => new Map(this.people().map((p) => [p.userId, p.name])));

  constructor() {
    effect(() => void this.load(this.id()));
  }

  protected statusName(id: string): string {
    return this.project()?.statuses.find((s) => s.id === id)?.name ?? '—';
  }

  protected tone(id: string): 'ok' | 'watch' | undefined {
    const c = this.project()?.statuses.find((s) => s.id === id)?.category;
    return c === 'Done' ? 'ok' : c === 'InProgress' ? 'watch' : undefined;
  }

  protected person(id: string | null): string | undefined {
    return id ? (this.names().get(id) ?? 'Former member') : undefined;
  }

  protected open(t: TicketRow): void {
    this.overlays.openSidePanel(TicketPanel, { key: t.key }, `Ticket ${t.key}`).closed.subscribe(() => void this.load(this.id()));
  }

  protected newTicket(): void {
    this.overlays
      .openDialog<string, CreateTicketData, CreateTicket>(CreateTicket, { projectId: this.id() }, 'New ticket')
      .closed.subscribe(() => void this.load(this.id()));
  }

  private async load(id: string): Promise<void> {
    try {
      const [p, tickets, members] = await Promise.all([this.projectsApi.get(id), this.api.list(id), this.projectsApi.members(id)]);
      this.project.set(p);
      this.tickets.set(tickets);
      this.people.set(members.filter((m) => m.userId).map((m) => ({ userId: m.userId!, name: m.name })));
    } catch (e) {
      this.error.set(problem(e).status === 404 ? 'This project doesn’t exist or you don’t have access.' : problem(e).title);
    }
  }
}
