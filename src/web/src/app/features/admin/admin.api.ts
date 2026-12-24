import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { OrgTheme } from '../../core/theme/org-theme';
import { Category, ProjectRole, Template } from '../projects/projects.api';

export interface OrgSettingsView {
  name: string;
  plan: string;
  timeZone: string;
  /** 0 = Sunday. */
  workingDays: number[];
  holidays: string[];
  /** When the two-factor rule was switched on; null = optional. */
  twoFactorRequiredAt: string | null;
  twoFactorDeadline: string | null;
  hasLogo: boolean;
}

export interface AuditPage {
  /** Every action in the log, for the filter. */
  actions: string[];
  more: boolean;
  entries: { id: string; at: string; who: string; action: string; target: string | null; detail: string | null; ip: string | null; userAgent: string | null }[];
}

export interface AuditFilter {
  q?: string;
  action?: string;
  from?: string;
  to?: string;
}

/** A project someone leaves behind when they are deactivated. */
export interface HandoverSeat {
  projectId: string;
  key: string;
  name: string;
  role: ProjectRole | null;
  /** They are its only Project Manager, so somebody must take over. */
  onlyManager: boolean;
  others: { userId: string; name: string }[];
  openTickets: number;
}

export interface EmailQueue {
  pending: number;
  failed: number;
  sentToday: number;
  items: { id: string; to: string; subject: string; status: string; attempts: number; error: string | null; createdAt: string }[];
}

export interface OrgIntegrations {
  configured: boolean;
  installations: { installationId: number; account: string; connectedAt: string }[];
  repos: { id: string; fullName: string; url: string; projects: number }[];
}

export interface WorkflowTemplate {
  template: Template;
  custom: boolean;
  statuses: { name: string; category: Category }[];
}

/** Admin console calls (FR-12.1). */
@Injectable({ providedIn: 'root' })
export class AdminApi {
  /** HTTP client for API calls. */
  private readonly http = inject(HttpClient);

  /** Name, calendar, two-factor rule and logo of the org. */
  settings(): Promise<OrgSettingsView> {
    return firstValueFrom(this.http.get<OrgSettingsView>('/api/org/settings'));
  }

  /**
   * Saves name and calendar.
   * @param body The settings.
   */
  saveSettings(body: Pick<OrgSettingsView, 'name' | 'timeZone' | 'workingDays' | 'holidays'>): Promise<unknown> {
    return firstValueFrom(this.http.put('/api/org/settings', body));
  }

  /** The org's look, and whether the plan allows its own colours. */
  theme(): Promise<{ theme: OrgTheme; canCustomize: boolean }> {
    return firstValueFrom(this.http.get<{ theme: OrgTheme; canCustomize: boolean }>('/api/org/theme'));
  }

  /**
   * Saves the org's look; the server refuses unreadable colours.
   * @param theme The theme.
   */
  saveTheme(theme: OrgTheme): Promise<unknown> {
    return firstValueFrom(this.http.put('/api/org/theme', theme));
  }

  /**
   * Makes two-factor mandatory or optional.
   * @param required True for mandatory.
   */
  requireTwoFactor(required: boolean): Promise<unknown> {
    return firstValueFrom(this.http.put('/api/org/two-factor', { required }));
  }

  /**
   * Uploads the logo, or removes it.
   * @param file PNG, JPEG or WebP up to 256 KB; null removes.
   */
  saveLogo(file: File | null): Promise<unknown> {
    return firstValueFrom(file ? this.http.put('/api/org/logo', file) : this.http.delete('/api/org/logo'));
  }

  /**
   * A page of the audit log, newest first.
   * @param filter Text, action and dates.
   * @param page Page number from 0.
   */
  audit(filter: AuditFilter, page: number): Promise<AuditPage> {
    return firstValueFrom(this.http.get<AuditPage>('/api/org/audit', { params: { ...filter, page } }));
  }

  /**
   * The filtered log as CSV.
   * @param filter Text, action and dates.
   */
  auditCsv(filter: AuditFilter): Promise<Blob> {
    return firstValueFrom(this.http.get('/api/org/audit/export.csv', { params: { ...filter }, responseType: 'blob' }));
  }

  /**
   * What someone would leave behind.
   * @param userId The person.
   */
  handover(userId: string): Promise<HandoverSeat[]> {
    return firstValueFrom(this.http.get<HandoverSeat[]>(`/api/org/members/${userId}/handover`));
  }

  /**
   * Ends someone's access and moves their open tickets.
   * @param userId The person.
   * @param handOvers Who takes over per project; null leaves the tickets unassigned.
   */
  deactivate(userId: string, handOvers: { projectId: string; toUserId: string | null }[]): Promise<unknown> {
    return firstValueFrom(this.http.post(`/api/org/members/${userId}/deactivate`, { handOvers }));
  }

  /**
   * Gives access back.
   * @param userId The person.
   */
  reactivate(userId: string): Promise<unknown> {
    return firstValueFrom(this.http.post(`/api/org/members/${userId}/reactivate`, {}));
  }

  /**
   * Removes someone's two-factor, for a lost phone.
   * @param userId The person.
   */
  resetTwoFactor(userId: string): Promise<unknown> {
    return firstValueFrom(this.http.post(`/api/org/members/${userId}/two-factor/reset`, {}));
  }

  /** Mail waiting or failed. */
  emails(): Promise<EmailQueue> {
    return firstValueFrom(this.http.get<EmailQueue>('/api/org/email-queue'));
  }

  /** Connected GitHub accounts and repositories. */
  integrations(): Promise<OrgIntegrations> {
    return firstValueFrom(this.http.get<OrgIntegrations>('/api/org/integrations'));
  }

  /** Starting statuses per project template. */
  workflows(): Promise<WorkflowTemplate[]> {
    return firstValueFrom(this.http.get<WorkflowTemplate[]>('/api/org/workflow-templates'));
  }

  /**
   * Saves one template; no statuses = back to the built-in ones.
   * @param template The template.
   * @param statuses The statuses in order.
   */
  saveWorkflow(template: Template, statuses: { name: string; category: Category }[]): Promise<unknown> {
    return firstValueFrom(this.http.put('/api/org/workflow-templates', { template, statuses }));
  }
}

/**
 * Hands a file to the browser's download.
 * @param doc The document.
 * @param blob The content.
 * @param name File name.
 */
export function saveFile(doc: Document, blob: Blob, name: string): void {
  const a = doc.createElement('a');
  a.href = URL.createObjectURL(blob);
  a.download = name;
  a.click();
  URL.revokeObjectURL(a.href);
}
