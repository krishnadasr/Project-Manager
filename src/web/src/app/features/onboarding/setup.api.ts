import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

/** Activation events the org has reached (FR-13.4). */
export type SetupEvent = 'signup_completed' | 'org_named' | 'invite_sent' | 'first_project_created' | 'first_ticket_created' | 'first_teammate_joined' | 'sample_deleted';

/** Setup and sample project calls (FR-13.2, 13.3). */
@Injectable({ providedIn: 'root' })
export class SetupApi {
  /** HTTP client for API calls. */
  private readonly http = inject(HttpClient);

  /** What is done so far. */
  state(): Promise<{ open: boolean; events: SetupEvent[] }> {
    return firstValueFrom(this.http.get<{ open: boolean; events: SetupEvent[] }>('/api/org/setup'));
  }

  /** Closes the "Getting started" card for the whole org. */
  close(): Promise<unknown> {
    return firstValueFrom(this.http.post('/api/org/setup/close', {}));
  }

  /**
   * Invites one person.
   * @param email Their address.
   * @param role Org role.
   */
  invite(email: string, role: 'Member' | 'Guest'): Promise<unknown> {
    return firstValueFrom(this.http.post('/api/org/invites', { email, role }));
  }

  /** Creates the sample project, or finds the one that is there. */
  createSample(): Promise<{ id: string }> {
    return firstValueFrom(this.http.post<{ id: string }>('/api/projects/sample', {}));
  }

  /**
   * Deletes the sample project with everything in it.
   * @param id The sample project.
   */
  deleteSample(id: string): Promise<unknown> {
    return firstValueFrom(this.http.delete(`/api/projects/${id}/sample`));
  }
}
