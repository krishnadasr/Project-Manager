import { DatePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, DOCUMENT, DestroyRef, Injectable, computed, effect, inject, input, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { problem } from '../../core/api/api';
import { BRAND } from '../../core/brand';
import { AskData, AskDialog } from '../../shared/ui/ask-dialog';
import { Badge } from '../../shared/ui/avatar-badge';
import { Button, Field } from '../../shared/ui/button';
import { Overlays } from '../../shared/ui/overlays';
import { Toasts } from '../../shared/ui/toast';
import { saveFile } from '../admin/admin.api';

export interface ImportPreview {
  headers: string[];
  /** Field key per column; null = not imported. */
  mapping: (string | null)[];
  fields: { key: string; label: string }[];
  total: number;
  ready: number;
  errorCount: number;
  errors: { row: number; message: string }[];
  warnings: { row: number; message: string }[];
  warningCount: number;
  sample: { row: number; title: string; type: string; priority: string; dueDate: string | null }[];
}

export interface PastImport {
  id: string;
  at: string;
  fileName: string;
  count: number;
  undoneAt: string | null;
  canUndo: boolean;
}

export interface ProjectExport {
  id: string;
  format: 'Csv' | 'Json';
  fileName: string;
  createdAt: string;
  ready: boolean;
  failed: boolean;
}

/** Project export and CSV import (FR-12.3). */
@Injectable({ providedIn: 'root' })
export class DataApi {
  /** HTTP client for API calls. */
  private readonly http = inject(HttpClient);

  /** Exports of the last day. */
  exports(projectId: string): Promise<ProjectExport[]> {
    return firstValueFrom(this.http.get<ProjectExport[]>(`/api/projects/${projectId}/exports`));
  }
  /** Starts an export; an email follows when it is ready. */
  startExport(projectId: string, format: 'Csv' | 'Json'): Promise<unknown> {
    return firstValueFrom(this.http.post(`/api/projects/${projectId}/exports`, { format }));
  }
  /** The last imports. */
  imports(projectId: string): Promise<PastImport[]> {
    return firstValueFrom(this.http.get<PastImport[]>(`/api/projects/${projectId}/imports`));
  }
  /** Dry run: nothing is saved. Without a mapping the server suggests one. */
  preview(projectId: string, csv: string, mapping?: (string | null)[]): Promise<ImportPreview> {
    return firstValueFrom(this.http.post<ImportPreview>(`/api/projects/${projectId}/imports/preview`, { csv, mapping }));
  }
  /** Creates the tickets. */
  run(projectId: string, csv: string, fileName: string, mapping: (string | null)[]): Promise<{ count: number; skipped: number }> {
    return firstValueFrom(this.http.post<{ count: number; skipped: number }>(`/api/projects/${projectId}/imports`, { csv, fileName, mapping }));
  }
  /** Deletes the tickets of an import. */
  undo(projectId: string, importId: string): Promise<{ deleted: number }> {
    return firstValueFrom(this.http.post<{ deleted: number }>(`/api/projects/${projectId}/imports/${importId}/undo`, {}));
  }
}

/** Largest file the page reads. */
const MAX_BYTES = 10 * 1024 * 1024;

/** Project settings > Import and export (canvas ImportCsv, FR-12.3). */
@Component({
  selector: 'app-data-tab',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, Badge, Button, Field],
  styles: `
    section { padding: 18px; margin-bottom: 16px; display: grid; gap: 12px; }
    h2 { margin: 0; font-size: 16px; }
    .drop { display: grid; place-items: center; gap: 4px; padding: 28px 16px; border: 1.5px dashed var(--line); border-radius: 14px; background: var(--sub); cursor: pointer; text-align: center; font: inherit; color: inherit; width: 100%; }
    .drop.over { border-color: var(--pri); background: var(--pri-soft); }
    .steps { display: flex; flex-wrap: wrap; gap: 6px 18px; padding: 0; margin: 0; list-style: none; color: var(--mut); }
    .steps [aria-current] { color: var(--pri); font-weight: 600; }
    .map { display: grid; grid-template-columns: minmax(0, 1fr) minmax(0, 1fr); gap: 8px 12px; align-items: center; max-width: 620px; }
    .map > span { overflow: hidden; text-overflow: ellipsis; }
    .rows { max-height: 220px; overflow: auto; margin: 0; padding: 10px 12px; border: 1px solid var(--line); border-radius: 12px; list-style: none; display: grid; gap: 4px; }
    .r { display: flex; flex-wrap: wrap; align-items: center; gap: 6px 12px; padding: 8px 0; }
    .r + .r { border-top: 1px solid var(--line); }
  `,
  template: `
    <section class="box" aria-labelledby="imp">
      <h2 id="imp">Import tickets</h2>
      <ol class="steps">
        <li [attr.aria-current]="step() === 1 ? 'step' : null">1 Upload</li>
        <li [attr.aria-current]="step() === 2 ? 'step' : null">2 Match columns</li>
        <li [attr.aria-current]="step() === 3 ? 'step' : null">3 Check and import</li>
      </ol>
      <input #file type="file" accept=".csv,text/csv" hidden (change)="read(file.files?.[0]); file.value = ''" />
      @if (step() === 1) {
        <button type="button" class="drop" [class.over]="over()" [disabled]="busy()" (click)="file.click()" (dragover)="$event.preventDefault(); over.set(true)" (dragleave)="over.set(false)" (drop)="$event.preventDefault(); over.set(false); read($event.dataTransfer?.files?.[0])">
          <b>{{ busy() ? 'Reading the file…' : 'Drop a .csv file here, or click to choose' }}</b>
          <span class="mut small">Up to 5,000 rows. A Jira CSV export works too.</span>
        </button>
      } @else if (preview(); as p) {
        <div class="mut small">{{ fileName() }} · {{ p.total }} {{ p.total === 1 ? 'row' : 'rows' }}</div>
        @if (step() === 2) {
          <div class="map">
            <b class="small">Column in your file</b><b class="small">Field in {{ brand }}</b>
            @for (h of p.headers; track $index; let column = $index) {
              <span>{{ h || 'Column ' + (column + 1) }}</span>
              <select appField [attr.aria-label]="'Field for column ' + h" (change)="map(column, $any($event.target).value || null)">
                <option value="">Don’t import</option>
                @for (f of p.fields; track f.key) {
                  <option [value]="f.key" [selected]="mapping()[column] === f.key">{{ f.label }}</option>
                }
              </select>
            }
          </div>
          <div class="row-wrap">
            <button appButton="primary" type="button" [disabled]="busy()" (click)="check()">Check the rows</button>
            <button appButton type="button" (click)="reset()">Choose another file</button>
          </div>
        } @else {
          <div role="status"><b class="num">{{ p.ready }} {{ p.ready === 1 ? 'row' : 'rows' }} ready</b> · <span [style.color]="p.errorCount ? 'var(--block)' : null">{{ p.errorCount }} {{ p.errorCount === 1 ? 'row has a problem' : 'rows have problems' }}</span>. Nothing is saved yet.</div>
          @if (p.errors.length) {
            <ul class="rows" aria-label="Rows with problems">
              @for (e of p.errors; track $index) {
                <li><b class="num">Row {{ e.row }}</b> {{ e.message }}</li>
              }
            </ul>
            <div class="row-wrap"><button appButton type="button" (click)="problemRows(p)">Download problem rows</button><span class="mut small">Rows with problems are left out. {{ p.errorCount > p.errors.length ? 'Showing the first ' + p.errors.length + '.' : '' }}</span></div>
          }
          @if (p.warnings.length) {
            <details><summary>{{ p.warningCount }} {{ p.warningCount === 1 ? 'note' : 'notes' }}: imported with a change</summary>
              <ul class="rows" style="margin-top:8px">
                @for (w of p.warnings; track $index) {
                  <li><b class="num">Row {{ w.row }}</b> {{ w.message }}</li>
                }
              </ul>
            </details>
          }
          @if (p.sample.length) {
            <div><b class="small">First tickets</b>
              @for (t of p.sample; track t.row) {
                <div class="r"><span class="grow">{{ t.title }}</span><span class="mut small">{{ t.type }} · {{ t.priority }}{{ t.dueDate ? ' · ' + (t.dueDate | date: 'd MMM y') : '' }}</span></div>
              }
            </div>
          }
          <div class="row-wrap">
            <button appButton="primary" type="button" [disabled]="busy() || !p.ready" (click)="run()">Import {{ p.ready }} {{ p.ready === 1 ? 'ticket' : 'tickets' }}</button>
            <button appButton type="button" [disabled]="busy()" (click)="step.set(2)">Back</button>
          </div>
        }
      }
      @if (error()) {
        <div class="alert" role="alert">{{ error() }}</div>
      }
      @if (past().length) {
        <div>
          <b>Recent imports</b>
          @for (i of past(); track i.id) {
            <div class="r">
              <span class="grow">{{ i.fileName }} <span class="mut small">{{ i.count }} tickets · {{ i.at | date: 'd MMM, HH:mm' }}</span></span>
              @if (i.undoneAt) {
                <app-badge>Undone</app-badge>
              } @else if (i.canUndo) {
                <button appButton type="button" [disabled]="busy()" (click)="undo(i)">Undo</button>
              }
            </div>
          }
          <div class="mut small">An import can be undone for 24 hours.</div>
        </div>
      }
    </section>

    @if (!importOnly()) {
    <section class="box" aria-labelledby="exp">
      <h2 id="exp">Export this project</h2>
      <div class="mut">Everything in it: tickets, comments, links and file names. CSV opens in a spreadsheet; JSON keeps every field. We email you when it is ready.</div>
      <div class="row-wrap">
        <button appButton type="button" [disabled]="busy()" (click)="export('Csv')">Export CSV</button>
        <button appButton type="button" [disabled]="busy()" (click)="export('Json')">Export JSON</button>
      </div>
      <div>
        @for (x of files(); track x.id) {
          <div class="r">
            <span class="grow">{{ x.fileName }} <span class="mut small">{{ x.createdAt | date: 'd MMM, HH:mm' }}</span></span>
            @if (x.ready) {
              <a appButton [href]="'/api/projects/' + projectId() + '/exports/' + x.id + '/download'">Download</a>
            } @else {
              <app-badge [tone]="x.failed ? 'late' : 'watch'">{{ x.failed ? 'Failed, try again' : 'Preparing' }}</app-badge>
            }
          </div>
        }
        @if (files().length) {
          <div class="mut small">Exports are deleted after 24 hours.</div>
        }
      </div>
    </section>
    }
  `,
})
export class DataTab {
  /** The project. */
  readonly projectId = input.required<string>();
  /** Setup wizard: only the import part. */
  readonly importOnly = input(false);
  /** Import and export API client. */
  private readonly api = inject(DataApi);
  /** Opens dialogs. */
  private readonly overlays = inject(Overlays);
  /** Shows toast messages. */
  private readonly toasts = inject(Toasts);
  /** Document (download link). */
  private readonly doc = inject(DOCUMENT);
  /** Product name. */
  protected readonly brand = BRAND.name;
  /** Wizard step, 1 to 3. */
  protected readonly step = signal(1);
  /** True while a file is dragged over the box. */
  protected readonly over = signal(false);
  /** True while a request is running (disables buttons). */
  protected readonly busy = signal(false);
  /** Error text to show; null when none. */
  protected readonly error = signal<string | null>(null);
  /** Name of the picked file. */
  protected readonly fileName = signal('');
  /** Its text. */
  private csv = '';
  /** The last dry run. */
  protected readonly preview = signal<ImportPreview | null>(null);
  /** Field per column. */
  protected readonly mapping = signal<(string | null)[]>([]);
  /** The last imports. */
  protected readonly past = signal<PastImport[]>([]);
  /** Exports of the last day. */
  protected readonly files = signal<ProjectExport[]>([]);
  /** True while an export is being made. */
  private readonly waiting = computed(() => this.files().some((x) => !x.ready && !x.failed));

  /** Loads both lists; looks again every few seconds while an export is being made. */
  constructor() {
    effect(() => void this.lists(this.projectId()));
    const timer = setInterval(() => this.waiting() && void this.lists(this.projectId()), 5000);
    inject(DestroyRef).onDestroy(() => clearInterval(timer));
  }

  /**
   * Reads the file and asks for a first mapping.
   * @param file The picked or dropped file.
   */
  protected async read(file: File | undefined): Promise<void> {
    if (!file) return;
    if (file.size > MAX_BYTES) {
      this.error.set('The file is over 10 MB. Split it into parts.');
      return;
    }
    await this.call(async () => {
      this.csv = await file.text();
      this.fileName.set(file.name);
      const p = await this.api.preview(this.projectId(), this.csv);
      this.preview.set(p);
      this.mapping.set(p.mapping);
      this.step.set(2);
    });
  }

  /**
   * Matches a column; a field can come from one column only.
   * @param column Column index.
   * @param field Field key, or null.
   */
  protected map(column: number, field: string | null): void {
    this.mapping.update((m) => m.map((f, i) => (i === column ? field : f === field ? null : f)));
  }

  /** Runs the dry run with the chosen mapping. */
  protected check(): Promise<void> {
    return this.call(async () => {
      this.preview.set(await this.api.preview(this.projectId(), this.csv, this.mapping()));
      this.step.set(3);
    });
  }

  /** Creates the tickets. */
  protected run(): Promise<void> {
    return this.call(async () => {
      const r = await this.api.run(this.projectId(), this.csv, this.fileName(), this.mapping());
      this.toasts.show(`${r.count} ${r.count === 1 ? 'ticket' : 'tickets'} imported.${r.skipped ? ` ${r.skipped} left out.` : ''}`);
      this.reset();
      await this.lists(this.projectId());
    });
  }

  /** Back to the first step. */
  protected reset(): void {
    this.csv = '';
    this.preview.set(null);
    this.error.set(null);
    this.step.set(1);
  }

  /**
   * The problems as a CSV file. A leading formula character gets a quote, as in the server's CSV files.
   * @param p The dry run.
   */
  protected problemRows(p: ImportPreview): void {
    const cell = (s: string) => `"${s.replace(/^(?=[=+\-@\t\r])/, "'").replaceAll('"', '""')}"`;
    saveFile(this.doc, new Blob(['\ufeffRow,Problem\r\n' + p.errors.map((e) => `${e.row},${cell(e.message)}`).join('\r\n')], { type: 'text/csv' }), 'problem-rows.csv');
  }

  /**
   * Undoes an import after a question.
   * @param i The import.
   */
  protected undo(i: PastImport): void {
    const data: AskData = { title: 'Undo this import?', body: `The ${i.count} tickets from ${i.fileName} are deleted for good, with any comments and changes made since.`, confirm: 'Delete them', danger: true };
    this.overlays.openDialog<true, AskData, AskDialog>(AskDialog, data, data.title).closed.subscribe((ok) => {
      if (!ok) return;
      void this.call(async () => {
        const r = await this.api.undo(this.projectId(), i.id);
        this.toasts.show(`${r.deleted} tickets deleted.`);
        await this.lists(this.projectId());
      });
    });
  }

  /**
   * Starts an export.
   * @param format CSV or JSON.
   */
  protected export(format: 'Csv' | 'Json'): Promise<void> {
    return this.call(async () => {
      await this.api.startExport(this.projectId(), format);
      this.toasts.show('Preparing the export. We email you when it is ready.');
      await this.lists(this.projectId());
    });
  }

  /**
   * Runs a call and shows its error.
   * @param work The call.
   */
  private async call(work: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await work();
    } catch (e) {
      this.error.set(problem(e).title);
    } finally {
      this.busy.set(false);
    }
  }

  /**
   * Reads imports and exports.
   * @param projectId The project.
   */
  private async lists(projectId: string): Promise<void> {
    const [past, files] = await Promise.all([this.api.imports(projectId).catch(() => []), this.api.exports(projectId).catch(() => [])]);
    this.past.set(past);
    this.files.set(files);
  }
}
