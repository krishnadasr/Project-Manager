import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { problem } from '../../core/api/api';
import { Badge } from '../../shared/ui/avatar-badge';
import { Button } from '../../shared/ui/button';
import { DriveApi, StorageUsage, fileSize } from '../drive/drive.api';
import { ProjectRow, ProjectsApi } from '../projects/projects.api';
import { AdminApi, EmailQueue, OrgIntegrations } from './admin.api';

/** Admin console > Storage: use against the plan (FR-17.9). */
@Component({
  selector: 'app-storage-status',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: `
    .box { padding: 16px; display: grid; gap: 8px; }
    .bar { height: 8px; border-radius: 4px; background: var(--track); overflow: hidden; }
    .bar i { display: block; height: 100%; background: var(--pri); }
    .bar i.full { background: var(--block); }
  `,
  template: `
    <div class="page-head"><h1>Storage</h1></div>
    @if (error()) {
      <div class="alert" role="alert">{{ error() }}</div>
    } @else if (storage(); as s) {
      <section class="box" aria-label="Storage">
        <b class="num">{{ size(s.usedBytes) }} of {{ size(s.quotaBytes) }} used</b>
        <div class="bar" role="meter" aria-label="Storage used" [attr.aria-valuenow]="pct()" aria-valuemin="0" aria-valuemax="100"><i [class.full]="pct() >= 90" [style.width.%]="pct()"></i></div>
        <span class="mut small">Files in every project's Drive and on tickets, including the trash.{{ pct() >= 90 ? ' Nearly full: empty the trash or upgrade the plan.' : '' }}</span>
      </section>
    } @else {
      <div class="mut">Loading…</div>
    }
  `,
})
export class StorageStatus {
  /** Bytes as text. */
  protected readonly size = fileSize;
  /** Use and quota; null while loading. */
  protected readonly storage = signal<StorageUsage | null>(null);
  /** Error text to show; null when none. */
  protected readonly error = signal<string | null>(null);
  /** Used share of the quota. */
  protected readonly pct = computed(() => {
    const s = this.storage();
    return s?.quotaBytes ? Math.min(100, Math.round((s.usedBytes / s.quotaBytes) * 100)) : 0;
  });

  /** Reads the usage. */
  constructor() {
    inject(DriveApi).storage().then((s) => this.storage.set(s), (e) => this.error.set(problem(e).title));
  }
}

/** Admin console > Email queue: mail waiting or failed. */
@Component({
  selector: 'app-email-status',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, Badge],
  template: `
    <div class="page-head"><h1>Email queue</h1></div>
    @if (error()) {
      <div class="alert" role="alert">{{ error() }}</div>
    } @else if (queue(); as q) {
      <div class="row-wrap" style="margin-bottom:12px">
        <app-badge tone="watch">{{ q.pending }} waiting</app-badge>
        <app-badge [tone]="q.failed ? 'late' : 'ok'">{{ q.failed }} failed</app-badge>
        <span class="mut small">{{ q.sentToday }} sent in the last 24 hours. Sign-up and password emails are not listed here.</span>
      </div>
      <section class="box" style="overflow-x:auto">
        <table class="table">
          <thead><tr><th>Created</th><th>To</th><th>Subject</th><th>Status</th><th>Attempts</th></tr></thead>
          <tbody>
            @for (m of q.items; track m.id) {
              <tr>
                <td class="num">{{ m.createdAt | date: 'd MMM, HH:mm' }}</td>
                <td data-label="To">{{ m.to }}</td>
                <td data-label="Subject">{{ m.subject }}@if (m.error) {<div class="mut small">{{ m.error }}</div>}</td>
                <td data-label="Status"><app-badge [tone]="m.status === 'Failed' ? 'late' : 'watch'">{{ m.status === 'Failed' ? 'Failed' : 'Waiting' }}</app-badge></td>
                <td data-label="Attempts" class="num">{{ m.attempts }}</td>
              </tr>
            } @empty {
              <tr><td colspan="5" class="mut">Nothing waiting and nothing failed.</td></tr>
            }
          </tbody>
        </table>
      </section>
    } @else {
      <div class="mut">Loading…</div>
    }
  `,
})
export class EmailStatus {
  /** The queue; null while loading. */
  protected readonly queue = signal<EmailQueue | null>(null);
  /** Error text to show; null when none. */
  protected readonly error = signal<string | null>(null);

  /** Reads the queue. */
  constructor() {
    inject(AdminApi).emails().then((q) => this.queue.set(q), (e) => this.error.set(problem(e).title));
  }
}

/** Admin console > Integrations: what is connected; projects connect their own repositories. */
@Component({
  selector: 'app-integrations-status',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, RouterLink, Badge],
  styles: `.box { padding: 16px; display: grid; gap: 10px; } .r { display: flex; flex-wrap: wrap; gap: 4px 12px; }`,
  template: `
    <div class="page-head"><h1>Integrations</h1></div>
    @if (error()) {
      <div class="alert" role="alert">{{ error() }}</div>
    } @else if (git(); as g) {
      <section class="box" aria-label="GitHub">
        <div class="row-wrap"><b class="grow">GitHub</b><app-badge [tone]="g.installations.length ? 'ok' : undefined">{{ g.installations.length ? 'Connected' : g.configured ? 'Not connected' : 'Not set up on this server' }}</app-badge></div>
        @for (i of g.installations; track i.installationId) {
          <div class="r"><span class="grow">{{ i.account }}</span><span class="mut small">since {{ i.connectedAt | date: 'd MMM y' }}</span></div>
        }
        @for (r of g.repos; track r.id) {
          <div class="r"><a class="grow" [href]="r.url" target="_blank" rel="noopener">{{ r.fullName }}</a><span class="mut small">{{ r.projects }} {{ r.projects === 1 ? 'project' : 'projects' }}</span></div>
        }
        <span class="mut small">Connect GitHub and pick repositories in a project: <a routerLink="/app/projects">Projects</a>, then Settings, Integrations.</span>
      </section>
    } @else {
      <div class="mut">Loading…</div>
    }
  `,
})
export class IntegrationsStatus {
  /** GitHub state; null while loading. */
  protected readonly git = signal<OrgIntegrations | null>(null);
  /** Error text to show; null when none. */
  protected readonly error = signal<string | null>(null);

  /** Reads the state. */
  constructor() {
    inject(AdminApi).integrations().then((g) => this.git.set(g), (e) => this.error.set(problem(e).title));
  }
}

/** Admin console > Import and export: each project's own page does the work. */
@Component({
  selector: 'app-data-status',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, Button],
  styles: `.r { display: flex; align-items: center; gap: 12px; padding: 10px 16px; } .r + .r { border-top: 1px solid var(--line); } .grow { min-width: 0; overflow-wrap: anywhere; }`,
  template: `
    <div class="page-head"><h1>Import and export</h1></div>
    <p class="mut">Import tickets from a CSV file into a project, or export everything in it.</p>
    <section class="box" aria-label="Projects">
      @for (p of projects(); track p.id) {
        <div class="r"><span class="grow"><b>{{ p.name }}</b>&ngsp;<span class="mut small">{{ p.key }}</span></span><a appButton [routerLink]="['/app/projects', p.id, 'settings', 'data']" [attr.aria-label]="'Open import and export of ' + p.name">Open</a></div>
      } @empty {
        <div class="r mut">{{ projects() ? 'No projects yet.' : 'Loading…' }}</div>
      }
    </section>
  `,
})
export class DataStatus {
  /** Projects; null while loading. */
  protected readonly projects = signal<ProjectRow[] | null>(null);

  /** Reads the projects. */
  constructor() {
    inject(ProjectsApi).list().then((p) => this.projects.set(p), () => this.projects.set([]));
  }
}
