import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { Priority } from '../tickets/tickets.api';

export type ResultStatus = 'NotRun' | 'Passed' | 'Failed' | 'Blocked' | 'Skipped';
export type Verdict = 'Ready' | 'AtRisk' | 'NotReady';

export interface Suite {
  id: string;
  name: string;
}

export interface StoryRef {
  id: string;
  key: string;
  title: string;
}

/** A row of the cases list. */
export interface CaseRow {
  id: string;
  /** Per-project number, shown as TC-n. */
  number: number;
  title: string;
  suiteId: string | null;
  priority: Priority;
  tags: string[];
  storyIds: string[];
  version: number;
  /** Number of steps. */
  steps: number;
  updatedAt: string;
  /** Newest result that was actually run; null = never run. */
  lastResult: ResultStatus | null;
  /** Linked stories with keys. */
  stories: StoryRef[];
}

/** One case, for the editor. */
export interface TestCase {
  id: string;
  number: number;
  title: string;
  suiteId: string | null;
  preconditions: string | null;
  steps: string[];
  expected: string | null;
  priority: Priority;
  tags: string[];
  version: number;
  stories: StoryRef[];
}

/** Editor values. */
export interface CaseForm {
  title: string;
  suiteId: string | null;
  preconditions: string | null;
  steps: string[];
  expected: string | null;
  priority: Priority;
  tags: string[];
  storyIds: string[];
}

/** Counts of a run; pass rate = passed ÷ (total − skipped), 1 decimal; null when nothing counts. */
export interface RunProgress {
  total: number;
  notRun: number;
  passed: number;
  failed: number;
  blocked: number;
  skipped: number;
  passRate: number | null;
}

export interface RunRow {
  id: string;
  name: string;
  sprintId: string | null;
  milestoneId: string | null;
  environment: string | null;
  assigneeUserId: string | null;
  createdAt: string;
  /** Set by Finish run: results are locked. */
  finishedAt: string | null;
  progress: RunProgress;
}

/** A case as it was when the run started, with its outcome. */
export interface RunResult {
  id: string;
  caseId: string;
  caseVersion: number;
  title: string;
  preconditions: string | null;
  steps: string[];
  expected: string | null;
  priority: Priority;
  status: ResultStatus;
  comment: string | null;
  byName: string | null;
  at: string | null;
  fileIds: string[];
  stories: StoryRef[];
  bug: { id: string; key: string } | null;
}

export interface Run extends RunRow {
  people: { userId: string; name: string; role: string }[];
  results: RunResult[];
}

/** New run: name, links and how to pick cases (nothing picked = every case). */
export interface RunForm {
  name: string;
  milestoneId: string | null;
  environment: string | null;
  assigneeUserId: string | null;
  suiteIds: string[];
  tags: string[];
}

export interface Readiness {
  milestone: { id: string; name: string; type: string; versionTag: string | null; targetDate: string | null };
  /** Open bugs by severity (Minor, Major, Critical, Blocker, None). */
  openBugs: Record<string, number>;
  latestRun: { id: string; name: string; createdAt: string; progress: RunProgress } | null;
  stories: number;
  storiesNotVerified: number;
  /** Open pull requests linked to the release's tickets (FR-15.3). */
  openPrs: number;
  verdict: Verdict;
  thresholds: { notReadyBelow: number; atRiskBelow: number };
}

/** Result buttons, in order. */
export const RESULT_ACTIONS: { status: ResultStatus; label: string; tone: 'ok' | 'block' | 'watch' | undefined }[] = [
  { status: 'Passed', label: 'Pass', tone: 'ok' },
  { status: 'Failed', label: 'Fail', tone: 'block' },
  { status: 'Blocked', label: 'Blocked', tone: 'watch' },
  { status: 'Skipped', label: 'Skip', tone: undefined },
];

/**
 * Badge tone of a result.
 * @param s The status.
 */
export function resultTone(s: ResultStatus): 'ok' | 'block' | 'watch' | undefined {
  return RESULT_ACTIONS.find((a) => a.status === s)?.tone;
}

/** Readable labels. */
export const VERDICT_LABEL: Record<Verdict, string> = { Ready: 'Ready', AtRisk: 'At risk', NotReady: 'Not ready' };
export const RESULT_LABEL: Record<ResultStatus, string> = { NotRun: 'Not run', Passed: 'Passed', Failed: 'Failed', Blocked: 'Blocked', Skipped: 'Skipped' };

/**
 * Pass rate as shown ("78.9%", or "—").
 * @param p Run progress.
 */
export function passRateText(p: RunProgress): string {
  return p.passRate === null ? '—' : `${p.passRate.toFixed(1)}%`;
}

/** Test cases, runs and release readiness (FR-14). */
@Injectable({ providedIn: 'root' })
export class QaApi {
  /** HTTP client for API calls. */
  private readonly http = inject(HttpClient);

  /**
   * Base URL of a project's QA routes.
   * @param projectId The project.
   */
  private base(projectId: string): string {
    return `/api/projects/${projectId}/qa`;
  }

  /**
   * Suites.
   * @param projectId The project.
   */
  suites(projectId: string): Promise<Suite[]> {
    return firstValueFrom(this.http.get<Suite[]>(`${this.base(projectId)}/suites`));
  }
  /**
   * Adds a suite.
   * @param projectId The project.
   * @param name Its name.
   */
  addSuite(projectId: string, name: string): Promise<Suite> {
    return firstValueFrom(this.http.post<Suite>(`${this.base(projectId)}/suites`, { name }));
  }
  /**
   * Live cases.
   * @param projectId The project.
   */
  cases(projectId: string): Promise<CaseRow[]> {
    return firstValueFrom(this.http.get<CaseRow[]>(`${this.base(projectId)}/cases`));
  }
  /**
   * One case.
   * @param projectId The project.
   * @param id The case.
   */
  getCase(projectId: string, id: string): Promise<TestCase> {
    return firstValueFrom(this.http.get<TestCase>(`${this.base(projectId)}/cases/${id}`));
  }
  /**
   * Creates or saves a case (a content change makes a new version).
   * @param projectId The project.
   * @param id The case; null for new.
   * @param form The values.
   */
  saveCase(projectId: string, id: string | null, form: CaseForm): Promise<{ id: string; version: number }> {
    return firstValueFrom(
      id
        ? this.http.put<{ id: string; version: number }>(`${this.base(projectId)}/cases/${id}`, form)
        : this.http.post<{ id: string; version: number }>(`${this.base(projectId)}/cases`, form),
    );
  }
  /**
   * Archives a case (old runs keep their copy).
   * @param projectId The project.
   * @param id The case.
   */
  archiveCase(projectId: string, id: string): Promise<unknown> {
    return firstValueFrom(this.http.delete(`${this.base(projectId)}/cases/${id}`));
  }
  /**
   * Runs, newest first.
   * @param projectId The project.
   */
  runs(projectId: string): Promise<RunRow[]> {
    return firstValueFrom(this.http.get<RunRow[]>(`${this.base(projectId)}/runs`));
  }
  /**
   * One run with its results.
   * @param projectId The project.
   * @param id The run.
   */
  run(projectId: string, id: string): Promise<Run> {
    return firstValueFrom(this.http.get<Run>(`${this.base(projectId)}/runs/${id}`));
  }
  /**
   * Starts a run from the picked cases.
   * @param projectId The project.
   * @param form The values.
   */
  addRun(projectId: string, form: RunForm): Promise<{ id: string; cases: number }> {
    return firstValueFrom(this.http.post<{ id: string; cases: number }>(`${this.base(projectId)}/runs`, form));
  }
  /**
   * Records a result.
   * @param projectId The project.
   * @param runId The run.
   * @param resultId The result.
   * @param body Status, note and files.
   */
  setResult(projectId: string, runId: string, resultId: string, body: { status: ResultStatus; comment: string | null; fileIds: string[] }): Promise<unknown> {
    return firstValueFrom(this.http.put(`${this.base(projectId)}/runs/${runId}/results/${resultId}`, body));
  }
  /**
   * Finishes a run: its results are locked.
   * @param projectId The project.
   * @param runId The run.
   */
  finishRun(projectId: string, runId: string): Promise<unknown> {
    return firstValueFrom(this.http.post(`${this.base(projectId)}/runs/${runId}/finish`, {}));
  }
  /**
   * Files a bug from a failed result, prefilled and linked.
   * @param projectId The project.
   * @param runId The run.
   * @param resultId The result.
   */
  fileBug(projectId: string, runId: string, resultId: string): Promise<{ id: string; key: string }> {
    return firstValueFrom(this.http.post<{ id: string; key: string }>(`${this.base(projectId)}/runs/${runId}/results/${resultId}/bug`, {}));
  }
  /**
   * Release readiness of a milestone.
   * @param projectId The project.
   * @param milestoneId The milestone.
   */
  readiness(projectId: string, milestoneId: string): Promise<Readiness> {
    return firstValueFrom(this.http.get<Readiness>(`/api/projects/${projectId}/milestones/${milestoneId}/readiness`));
  }
}
