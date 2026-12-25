import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, Injectable, inject, input, linkedSignal, output, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { MultiSelect, Option } from '../../shared/ui/multi-select';

/** A project label and how many tickets use it. */
export interface Label {
  name: string;
  tickets: number;
}

/** Client of a project's labels. */
@Injectable({ providedIn: 'root' })
export class LabelsApi {
  /** HTTP client for API calls. */
  private readonly http = inject(HttpClient);

  /**
   * The labels of a project: those added in its settings and those in use.
   * @param projectId The project.
   */
  list(projectId: string): Promise<Label[]> {
    return firstValueFrom(this.http.get<Label[]>(`/api/projects/${projectId}/labels`));
  }
  /**
   * Adds a label.
   * @param projectId The project.
   * @param name The label.
   */
  add(projectId: string, name: string): Promise<unknown> {
    return firstValueFrom(this.http.post(`/api/projects/${projectId}/labels`, { name }));
  }
  /**
   * Renames a label on the list, on every ticket and in saved filters. An existing name merges the two.
   * @param projectId The project.
   * @param name The label.
   * @param to Its new name.
   */
  rename(projectId: string, name: string, to: string): Promise<unknown> {
    return firstValueFrom(this.http.put(`/api/projects/${projectId}/labels`, { name, to }));
  }
  /**
   * Deletes a label.
   * @param projectId The project.
   * @param name The label.
   * @param replaceWith Label its tickets get instead; none = they lose it.
   */
  remove(projectId: string, name: string, replaceWith?: string): Promise<unknown> {
    return firstValueFrom(this.http.delete(`/api/projects/${projectId}/labels`, { params: { name, ...(replaceWith ? { replaceWith } : {}) } }));
  }
}

/** Picks a ticket's labels from the project's list; a new one can be typed. Emits once, when the list closes. */
@Component({
  selector: 'app-label-picker',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MultiSelect],
  template: `<app-multi-select class="wide" label="Labels" [empty]="empty()" join=", " [creatable]="true" [disabled]="disabled()" [options]="options()" [(value)]="draft" (opened)="load()" (closed)="done()" />`,
})
export class LabelPicker {
  /** The project whose labels are offered. */
  readonly projectId = input.required<string>();
  /** The ticket's labels. */
  readonly value = input<string[]>([]);
  /** Shown without labels. */
  readonly empty = input('None');
  /** Read-only. */
  readonly disabled = input(false);
  /** The labels after a change. */
  readonly changed = output<string[]>();
  protected readonly draft = linkedSignal(() => this.value());
  protected readonly options = signal<Option[]>([]);
  private readonly api = inject(LabelsApi);

  /** Loads the project's labels; without them typing still works. */
  protected async load(): Promise<void> {
    this.options.set((await this.api.list(this.projectId()).catch(() => [])).map((l) => ({ value: l.name, label: l.name })));
  }

  /** Emits when something changed. */
  protected done(): void {
    if (this.draft().join() !== this.value().join()) this.changed.emit(this.draft());
  }
}
