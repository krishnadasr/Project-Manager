import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

/** FR-15.4 rules of a project. */
export interface GitAutomation {
  prOpened: boolean;
  prMerged: boolean;
  branchCreated: boolean;
  /** Target status of each rule; null = "Not set" (nothing picked and no status matches by name). */
  prOpenedStatusId: string | null;
  prMergedStatusId: string | null;
  branchStatusId: string | null;
}

/** A repo linked to the project. */
export interface LinkedRepo {
  id: string;
  fullName: string;
  url: string;
}

/** A repo the org's installation can see. */
export interface AvailableRepo {
  installationId: number;
  externalId: string;
  fullName: string;
  url: string;
}

/** Project settings → Integrations data (no tokens, ever). */
export interface GitStatus {
  provider: string;
  configured: boolean;
  canManage: boolean;
  installations: { installationId: number; account: string }[];
  repos: LinkedRepo[];
  automation: GitAutomation;
  /** The project's workflow statuses, for the rule targets. */
  statuses: { id: string; name: string }[];
}

/** passed / failed / running, or null when there are no checks. */
export type BuildState = 'passed' | 'failed' | 'running' | null;

/** A ticket's Development section (FR-15.3, FR-15.5). */
export interface Development {
  branches: { name: string; deleted: boolean; repo: string; url: string }[];
  pullRequests: {
    number: number;
    title: string;
    state: 'open' | 'closed' | 'merged';
    draft: boolean;
    review: 'approved' | 'changes_requested' | null;
    author: string;
    url: string;
    mergedAt: string | null;
    repo: string;
    build: BuildState;
  }[];
  commits: { sha: string; message: string; author: string; at: string; url: string }[];
  build: BuildState;
  cycle: { firstCommitAt: string | null; prOpenedAt: string | null; prMergedAt: string | null; verifiedAt: string | null };
}

/** A board card's Git hint. */
export interface GitIndicator {
  ticketId: string;
  pr: 'open' | 'draft' | 'merged' | 'closed';
  build: BuildState;
}

/** FR-15 GitHub integration API. */
@Injectable({ providedIn: 'root' })
export class GitApi {
  /** HTTP client for API calls. */
  private readonly http = inject(HttpClient);

  /**
   * Setup state, linked repos and rules.
   * @param projectId The project.
   */
  status(projectId: string): Promise<GitStatus> {
    return firstValueFrom(this.http.get<GitStatus>(this.base(projectId)));
  }

  /**
   * The GitHub install page URL (PM / Org Admin only).
   * @param projectId The project.
   */
  connect(projectId: string): Promise<{ url: string }> {
    return firstValueFrom(this.http.post<{ url: string }>(`${this.base(projectId)}/connect`, {}));
  }

  /**
   * Repos the org's installation can see that this project doesn't use yet.
   * @param projectId The project.
   */
  available(projectId: string): Promise<AvailableRepo[]> {
    return firstValueFrom(this.http.get<AvailableRepo[]>(`${this.base(projectId)}/available`));
  }

  /**
   * Links a repo to the project.
   * @param projectId The project.
   * @param repo The repo picked.
   */
  link(projectId: string, repo: AvailableRepo): Promise<LinkedRepo> {
    return firstValueFrom(this.http.post<LinkedRepo>(`${this.base(projectId)}/repos`, { installationId: repo.installationId, externalId: repo.externalId }));
  }

  /**
   * Unlinks a repo from the project.
   * @param projectId The project.
   * @param repoId The linked repo.
   */
  unlink(projectId: string, repoId: string): Promise<unknown> {
    return firstValueFrom(this.http.delete(`${this.base(projectId)}/repos/${repoId}`));
  }

  /**
   * Saves the automation rules.
   * @param projectId The project.
   * @param rules The rules.
   */
  setAutomation(projectId: string, rules: GitAutomation): Promise<GitAutomation> {
    return firstValueFrom(this.http.put<GitAutomation>(`${this.base(projectId)}/automation`, rules));
  }

  /**
   * A ticket's branches, PRs, commits, build and cycle times.
   * @param ticketId The ticket.
   */
  development(ticketId: string): Promise<Development> {
    return firstValueFrom(this.http.get<Development>(`/api/tickets/${ticketId}/development`));
  }

  /**
   * PR/build hints for the board.
   * @param projectId The project.
   */
  indicators(projectId: string): Promise<GitIndicator[]> {
    return firstValueFrom(this.http.get<GitIndicator[]>(`/api/projects/${projectId}/git/indicators`));
  }

  private base(projectId: string): string {
    return `/api/projects/${projectId}/integrations/github`;
  }
}
