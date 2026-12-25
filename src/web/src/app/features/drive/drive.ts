import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, viewChild } from '@angular/core';
import { RouterLink } from '@angular/router';
import { problem } from '../../core/api/api';
import { AuthService } from '../../core/auth/auth.service';
import { Button, Field } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { Toasts } from '../../shared/ui/toast';
import { AskData, AskDialog } from '../../shared/ui/ask-dialog';
import { Overlays } from '../../shared/ui/overlays';
import { firstValueFrom } from 'rxjs';
import { LAST_PROJECT_KEY } from '../board/project-board';
import { Project, ProjectsApi } from '../projects/projects.api';
import { Attachments } from './attachments';
import { openPreview } from './file-preview';
import { Drive as DriveData, DriveApi, DriveFile, DriveFolder, UsedIn, fileKind, fileSize } from './drive.api';

/** Where the user is: every live file, the trash, the Assets folder, or one folder. */
type Place = 'all' | 'trash' | 'assets' | string;

interface Group {
  label: string;
  files: DriveFile[];
}

/**
 * Canvas Drive / MobileDrive (FR-17): folder tree, list or grid, breadcrumbs, upload, folders and dated folders,
 * rename, move, trash and restore. Assets is made by the system and shows each file's "Used in" tickets.
 */
@Component({
  selector: 'app-drive',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, DatePipe, Button, Field, Icon, Attachments],
  styles: `
    .layout { display: grid; grid-template-columns: 220px minmax(0, 1fr) 280px; gap: 20px; align-items: start; }
    .layout.nofile { grid-template-columns: 220px minmax(0, 1fr); }
    .tree { padding: 12px; display: grid; gap: 2px; background: var(--glass); }
    .node { display: flex; align-items: center; gap: 8px; width: 100%; min-height: 36px; padding: 6px 8px; border: 0; border-radius: 10px; background: transparent; color: var(--ink); font: inherit; text-align: left; cursor: pointer; }
    .node span { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .node.on { background: var(--pri-soft); font-weight: 600; }
    .node.on app-icon { color: var(--pri); }
    .bar { height: 6px; border-radius: 3px; background: var(--track); overflow: hidden; }
    .bar i { display: block; height: 100%; background: var(--pri); }
    .main { display: grid; gap: 12px; min-width: 0; }
    .tools { display: flex; flex-wrap: wrap; align-items: center; gap: 8px; }
    .crumbs { display: flex; flex-wrap: wrap; gap: 4px; align-items: center; font-weight: 600; }
    .crumbs button { border: 0; background: none; color: var(--link); font: inherit; cursor: pointer; padding: 0; }
    .pick { border: 0; background: none; padding: 0; font: inherit; color: var(--ink); cursor: pointer; display: inline-flex; align-items: center; gap: 8px; text-align: left; min-width: 0; }
    .pick b { overflow-wrap: break-word; } @media (min-width: 768px) { td .pick { min-width: 190px; } }
    tr.sel { background: var(--pri-soft); }
    .ico { width: 28px; height: 28px; border-radius: 6px; flex: none; object-fit: cover; display: grid; place-items: center; background: var(--track); color: var(--mut); }
    .grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(140px, 1fr)); gap: 10px; }
    .tile { display: grid; gap: 6px; padding: 8px; border: 1px solid var(--line); border-radius: 12px; background: var(--card); color: var(--ink); font: inherit; text-align: left; cursor: pointer; min-width: 0; }
    .tile.sel { border-color: var(--pri); }
    .tile .ico { width: 100%; height: 90px; }
    .tile b { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; font-size: 13px; }
    .details { padding: 16px; display: grid; gap: 12px; position: sticky; top: 12px; }
    .details h2 { margin: 0; font-size: 15px; overflow-wrap: anywhere; }
    .preview { width: 100%; max-height: 220px; object-fit: contain; border-radius: 10px; background: var(--track); }
    .used { display: grid; gap: 2px; padding: 10px; border-radius: 12px; background: var(--card); border: 1px solid var(--line); text-decoration: none; color: var(--ink); }
    .used b { color: var(--link); }
    h3 { font-size: 13px; margin: 8px 0 0; }
    @media (max-width: 1100px) { .layout, .layout.nofile { grid-template-columns: 200px minmax(0, 1fr); } .details { grid-column: 1 / -1; position: static; } }
    @media (max-width: 767px) { .layout, .layout.nofile { grid-template-columns: minmax(0, 1fr); } .tree { grid-template-columns: 1fr; } }
  `,
  template: `
    @if (project(); as p) {
      <div class="mut small"><a routerLink="/app/projects">Projects</a> / <a [routerLink]="['/app/projects', id()]">{{ p.name }}</a></div>
      <div class="page-head">
        <h1 class="grow">Drive</h1>
        @if (canUpload()) {
          <button appButton type="button" (click)="newFolder.set({ dated: false })"><app-icon name="plus" [size]="16" />Folder</button>
          <button appButton type="button" (click)="newFolder.set({ dated: true })"><app-icon name="calendar" [size]="16" />Dated folder</button>
          @if (uploadHere() !== undefined) {
            <button appButton="primary" type="button" (click)="uploader()?.openPicker()"><app-icon name="upload" [size]="16" />Upload</button>
          }
        }
      </div>

      @if (newFolder(); as nf) {
        <form class="box row-wrap" style="padding:12px;margin-bottom:12px" (submit)="$event.preventDefault(); createFolder(nf.dated, folderName.value)">
          <label class="label grow"
            >{{ nf.dated ? 'Title after ' + today() + ' (optional)' : 'Folder name' }}
            <input appField #folderName maxlength="100" [placeholder]="nf.dated ? 'Sprint review' : 'Specs'" />
          </label>
          <span class="mut small">In {{ placeName() }}</span>
          <button appButton="primary" type="submit" [disabled]="busy()">Create</button>
          <button appButton type="button" (click)="newFolder.set(null)">Cancel</button>
        </form>
      }

      @if (data(); as d) {
        <div class="layout" [class.nofile]="!selected()">
          <nav class="box tree" aria-label="Folders">
            <div class="mut small" style="padding:4px 8px">Folders</div>
            <button class="node" type="button" [class.on]="place() === 'all'" [attr.aria-current]="place() === 'all' ? 'page' : null" (click)="go('all')">
              <app-icon name="drive" [size]="16" /><span>All files</span>
            </button>
            <button class="node" type="button" [class.on]="place() === 'assets'" [attr.aria-current]="place() === 'assets' ? 'page' : null" (click)="go('assets')">
              <app-icon name="link" [size]="16" /><span>Assets (automatic)</span>
            </button>
            @for (n of tree(); track n.folder.id) {
              <button
                class="node"
                type="button"
                [style.padding-left.px]="8 + n.depth * 16"
                [class.on]="place() === n.folder.id"
                [attr.aria-current]="place() === n.folder.id ? 'page' : null"
                (click)="go(n.folder.id)"
              >
                <app-icon [name]="n.folder.kind === 'Dated' ? 'calendar' : 'projects'" [size]="16" /><span>{{ n.folder.name }}</span>
              </button>
            }
            <button class="node" type="button" [class.on]="place() === 'trash'" [attr.aria-current]="place() === 'trash' ? 'page' : null" (click)="go('trash')">
              <app-icon name="trash" [size]="16" /><span>Trash (30 days)</span>
            </button>
            <div class="mut small" style="padding:12px 8px 4px">Storage: {{ size(d.storage.usedBytes) }} of {{ size(d.storage.quotaBytes) }}</div>
            <div class="bar" role="img" [attr.aria-label]="storagePct() + '% of storage used'" style="margin:0 8px"><i [style.width.%]="storagePct()"></i></div>
          </nav>

          <section class="main" aria-label="Files">
            <div class="tools">
              <div class="crumbs grow">
                @for (c of crumbs(); track c.id; let last = $last) {
                  @if (last) {
                    <span>{{ c.name }}</span>
                  } @else {
                    <button type="button" (click)="go(c.id)">{{ c.name }}</button><span class="mut">/</span>
                  }
                }
              </div>
              @if (current(); as f) {
                @if (canChange(f.createdBy)) {
                  <button appButton="flat" type="button" (click)="renameFolder(f)"><app-icon name="edit" [size]="16" />Rename</button>
                  <label class="label" style="flex-direction:row;align-items:center;gap:6px"
                    ><span class="sr-only">Move folder to</span>
                    <select appField aria-label="Move folder to" (change)="moveFolder(f, $any($event.target).value)">
                      <option value="">Move to…</option>
                      <option value="root">Top level</option>
                      @for (n of tree(); track n.folder.id) {
                        @if (n.folder.id !== f.id) {
                          <option [value]="n.folder.id">{{ '— '.repeat(n.depth) }}{{ n.folder.name }}</option>
                        }
                      }
                    </select>
                  </label>
                  <button appButton="flat" type="button" (click)="deleteFolder(f)"><app-icon name="trash" [size]="16" />Delete folder</button>
                }
              }
            </div>
            @if (place() === 'assets') {
              <div class="row-wrap">
                <span class="mut grow">Every ticket attachment appears here automatically. Same file, not a copy.</span>
                <div class="tabs" role="tablist" aria-label="Group by" style="margin:0;padding:0">
                  <button [appButton]="assetsBy() === 'ticket' ? 'primary' : ''" type="button" role="tab" [attr.aria-selected]="assetsBy() === 'ticket'" (click)="assetsBy.set('ticket')">By ticket</button>
                  <button [appButton]="assetsBy() === 'date' ? 'primary' : ''" type="button" role="tab" [attr.aria-selected]="assetsBy() === 'date'" (click)="assetsBy.set('date')">By date</button>
                </div>
              </div>
            }
            @if (place() === 'trash') {
              <div class="mut">Files stay here for 30 days, then they are deleted for good.</div>
            }
            <div class="tools">
              <div class="seg glass" role="tablist" aria-label="View">
                <button type="button" role="tab" [attr.aria-selected]="view() === 'list'" (click)="view.set('list')"><app-icon name="list" [size]="14" /> List</button>
                <button type="button" role="tab" [attr.aria-selected]="view() === 'grid'" (click)="view.set('grid')"><app-icon name="more" [size]="14" /> Grid</button>
              </div>
              <span class="grow"></span>
              <select appField aria-label="Sort by" [value]="sort()" (change)="sort.set($any($event.target).value)" style="width:auto">
                <option value="date">Newest first</option>
                <option value="name">Name</option>
                <option value="size">Largest first</option>
              </select>
              <select appField aria-label="File type" [value]="kind()" (change)="kind.set($any($event.target).value)" style="width:auto">
                <option value="">All types</option>
                @for (k of kinds(); track k) {
                  <option [value]="k">{{ k }}</option>
                }
              </select>
            </div>

            @if (canUpload() && uploadHere() !== undefined) {
              <app-attachments #up [projectId]="id()" [folder]="uploadHere()" [canAdd]="true" (changed)="load()" />
            }

            @if (subfolders().length) {
              <div class="box" style="padding:6px">
                @for (f of subfolders(); track f.id) {
                  <button class="node" type="button" (click)="go(f.kind === 'Assets' ? 'assets' : f.id)">
                    <app-icon [name]="f.kind === 'Dated' ? 'calendar' : f.kind === 'Assets' ? 'link' : 'projects'" [size]="16" />
                    <span class="grow">{{ f.kind === 'Assets' ? 'Assets' : f.name }}</span>
                    <span class="mut small">{{ countIn(f.id) }} files</span>
                  </button>
                }
              </div>
            }

            @for (g of groups(); track g.label) {
              @if (g.label) {
                <h3>{{ g.label }}</h3>
              }
              @if (view() === 'list') {
                <div class="box" style="overflow-x:auto">
                  <table class="table">
                    <thead>
                      <tr><th>Name</th><th>Type</th><th>Size</th><th>Added</th><th>By</th></tr>
                    </thead>
                    <tbody>
                      @for (f of g.files; track f.id) {
                        <tr [class.sel]="selected()?.id === f.id">
                          <td>
                            <button class="pick" type="button" [attr.aria-pressed]="selected()?.id === f.id" (click)="select(f)">
                              @if (f.image) {
                                <img class="ico" [src]="thumb(f)" alt="" loading="lazy" />
                              } @else {
                                <span class="ico"><app-icon name="file" [size]="16" /></span>
                              }
                              <b>{{ f.name }}</b>
                            </button>
                          </td>
                          <td class="mut" data-label="Type">{{ kindOf(f.name) }}</td>
                          <td class="mut num" data-label="Size">{{ size(f.size) }}</td>
                          <td class="mut num" data-label="Added">{{ f.createdAt | date: 'd MMM' }}</td>
                          <td class="mut" data-label="By">{{ f.uploadedByName }}</td>
                        </tr>
                      }
                    </tbody>
                  </table>
                </div>
              } @else {
                <div class="grid">
                  @for (f of g.files; track f.id) {
                    <button class="tile" type="button" [class.sel]="selected()?.id === f.id" [attr.aria-pressed]="selected()?.id === f.id" (click)="select(f)">
                      @if (f.image) {
                        <img class="ico" [src]="thumb(f)" alt="" loading="lazy" />
                      } @else {
                        <span class="ico"><app-icon name="file" [size]="28" /></span>
                      }
                      <b>{{ f.name }}</b>
                      <span class="mut small">{{ size(f.size) }} · {{ kindOf(f.name) }}</span>
                    </button>
                  }
                </div>
              }
            } @empty {
              @if (!subfolders().length) {
                <div class="box mut" style="padding:20px;text-align:center">
                  {{ place() === 'trash' ? 'The trash is empty.' : place() === 'assets' ? 'Files attached to tickets will appear here.' : 'No files here yet.' }}
                </div>
              }
            }
          </section>

          @if (selected(); as f) {
            <aside class="box details" aria-label="File details">
              <div class="row-wrap">
                <h2 class="grow">{{ f.name }}</h2>
                <button appButton="icon" class="flat" type="button" aria-label="Close details" (click)="selectedId.set(null)"><app-icon name="close" [size]="16" /></button>
              </div>
              @if (f.image) {
                <img class="preview" [src]="thumb(f)" [alt]="'Preview of ' + f.name" />
              } @else if (f.preview) {
                <a appButton [href]="url(f)" target="_blank" rel="noopener" (click)="preview($event, f)"><app-icon name="expand" [size]="16" />Open preview</a>
              }
              <div class="mut small">{{ size(f.size) }} · added {{ f.createdAt | date: 'd MMM y' }} by {{ f.uploadedByName }}</div>
              @if (f.deletedAt) {
                <div class="mut small">In the trash since {{ f.deletedAt | date: 'd MMM' }}.</div>
              }
              @if (f.usedIn.length) {
                <b>Used in {{ f.usedIn.length }} ticket{{ f.usedIn.length === 1 ? '' : 's' }}</b>
                @for (u of uniqueTickets(f.usedIn); track u.ticketId) {
                  <a class="used" [routerLink]="['/app/tickets', u.key]"><b>{{ u.key }}</b><span class="small">{{ u.title }}</span></a>
                }
              }
              @if (renaming()) {
                <form class="stack" (submit)="$event.preventDefault(); rename(f, newName.value)">
                  <label class="label">New name <input appField #newName [value]="f.name" maxlength="200" /></label>
                  <div class="row-wrap">
                    <button appButton="primary" type="submit">Save</button>
                    <button appButton type="button" (click)="renaming.set(false)">Cancel</button>
                  </div>
                </form>
              }
              @if (warn(); as w) {
                <div class="alert" role="alert">
                  <b>This file is used in {{ w.length }} ticket{{ w.length === 1 ? '' : 's' }}:</b>
                  {{ ticketKeys(w) }}. Deleting it removes it from {{ w.length === 1 ? 'that ticket' : 'those tickets' }} too.
                </div>
                <div class="row-wrap">
                  <button appButton="danger" type="button" (click)="remove(f, true)">Delete anyway</button>
                  <button appButton type="button" (click)="warn.set(null)">Keep it</button>
                </div>
              }
              <div class="row-wrap">
                <a appButton [href]="url(f, true)"><app-icon name="download" [size]="16" />Download</a>
                @if (canChange(f.uploadedBy)) {
                  @if (f.deletedAt) {
                    <button appButton type="button" (click)="restore(f)"><app-icon name="restore" [size]="16" />Restore</button>
                  } @else {
                    <button appButton type="button" (click)="renaming.set(true)"><app-icon name="edit" [size]="16" />Rename</button>
                    @if (f.folderId !== assetsId()) {
                      <select appField aria-label="Move file to" (change)="move(f, $any($event.target).value)" style="width:auto">
                        <option value="">Move to…</option>
                        <option value="root">Top level</option>
                        @for (n of tree(); track n.folder.id) {
                          <option [value]="n.folder.id">{{ '— '.repeat(n.depth) }}{{ n.folder.name }}</option>
                        }
                      </select>
                    }
                    <button appButton type="button" (click)="remove(f, false)"><app-icon name="trash" [size]="16" />Delete</button>
                  }
                }
              </div>
            </aside>
          }
        </div>
      } @else if (error()) {
        <div class="alert" role="alert">{{ error() }}</div>
      } @else {
        <div class="mut">Loading Drive…</div>
      }
    } @else if (error()) {
      <div class="alert" role="alert">{{ error() }}</div>
    }
  `,
})
export class Drive {
  /** Project id from the route. */
  readonly id = input.required<string>();

  /** Drive API client. */
  private readonly api = inject(DriveApi);
  /** Projects API client. */
  private readonly projects = inject(ProjectsApi);
  /** Shows toast messages. */
  private readonly toasts = inject(Toasts);
  /** Opens dialogs (folder rename). */
  private readonly overlays = inject(Overlays);
  /** The signed-in user. */
  private readonly auth = inject(AuthService);

  /**
   * PDF inline in a dialog on wide screens; phones open a new tab.
   * @param e The click.
   * @param f The file.
   */
  protected preview(e: MouseEvent, f: DriveFile): void {
    if (this.project() && openPreview(this.overlays, this.project()!.id, f)) e.preventDefault();
  }

  /** The project (name, permissions, time zone). */
  protected readonly project = signal<Project | null>(null);
  /** Folders, files and storage. */
  protected readonly data = signal<DriveData | null>(null);
  /** Error text to show; null when none. */
  protected readonly error = signal<string | null>(null);
  /** True while a folder is being made. */
  protected readonly busy = signal(false);
  /** Where the user is. */
  protected readonly place = signal<Place>('all');
  /** List or grid. */
  protected readonly view = signal<'list' | 'grid'>('list');
  /** Sort order. */
  protected readonly sort = signal<'date' | 'name' | 'size'>('date');
  /** File type filter ("" = all). */
  protected readonly kind = signal('');
  /** Assets grouping. */
  protected readonly assetsBy = signal<'ticket' | 'date'>('ticket');
  /** The file shown in the details panel. */
  protected readonly selectedId = signal<string | null>(null);
  /** True while the rename form is open. */
  protected readonly renaming = signal(false);
  /** Tickets that still use the file the user is deleting. */
  protected readonly warn = signal<UsedIn[] | null>(null);
  /** New folder form; null when closed. */
  protected readonly newFolder = signal<{ dated: boolean } | null>(null);
  /** The upload box (header Upload button opens its picker). */
  protected readonly uploader = viewChild<Attachments>('up');
  /** Bytes as text, for the template. */
  protected readonly size = fileSize;
  /** Type label, for the template. */
  protected readonly kindOf = fileKind;

  /** The project's permissions. */
  private readonly perms = computed(() => this.project()?.permissions ?? []);
  /** True when the user may upload and make folders. */
  protected readonly canUpload = computed(() => this.perms().includes('file.upload'));
  /** The Assets folder id; null until the first attachment. */
  protected readonly assetsId = computed(() => this.data()?.folders.find((f) => f.kind === 'Assets')?.id ?? null);
  /** Today in the project's time zone (dated folder names). */
  protected readonly today = computed(() => new Date().toLocaleDateString('en-CA', { timeZone: this.project()?.timeZone || undefined }));
  /** Used share of the storage quota. */
  protected readonly storagePct = computed(() => {
    const s = this.data()?.storage;
    return s && s.quotaBytes ? Math.min(100, Math.round((s.usedBytes / s.quotaBytes) * 1000) / 10) : 0;
  });

  /** Folders (not Assets) in tree order with their depth. */
  protected readonly tree = computed(() => {
    const folders = (this.data()?.folders ?? []).filter((f) => f.kind !== 'Assets');
    const out: { folder: DriveFolder; depth: number }[] = [];
    const walk = (parent: string | null, depth: number) => {
      for (const f of folders.filter((x) => x.parentId === parent)) {
        out.push({ folder: f, depth });
        walk(f.id, depth + 1);
      }
    };
    walk(null, 0);
    return out;
  });

  /** The open folder (normal or dated), if any. */
  protected readonly current = computed(() => this.data()?.folders.find((f) => f.id === this.place() && f.kind !== 'Assets') ?? null);

  /** Where uploads go here: a folder id, null for the top level, undefined where uploads aren't possible (Assets, Trash). */
  protected readonly uploadHere = computed<string | null | undefined>(() =>
    this.place() === 'all' ? null : this.place() === 'trash' || this.place() === 'assets' ? undefined : this.place(),
  );

  /** Breadcrumbs from Drive to the open folder. */
  protected readonly crumbs = computed(() => {
    const p = this.place();
    const names: Record<string, string> = { all: 'All files', trash: 'Trash', assets: 'Assets' };
    if (names[p]) return [{ id: 'all', name: 'Drive' }, ...(p === 'all' ? [] : [{ id: p, name: names[p] }])];
    const chain: { id: string; name: string }[] = [];
    const folders = this.data()?.folders ?? [];
    for (let f = folders.find((x) => x.id === p); f; f = folders.find((x) => x.id === f!.parentId)) chain.unshift({ id: f.id, name: f.name });
    return [{ id: 'all', name: 'Drive' }, ...chain];
  });

  /** Name of the current place, for the new-folder form. */
  protected readonly placeName = computed(() => this.current()?.name ?? 'the top level');

  /** Folders shown above the files: top-level ones in All files, children in a folder. */
  protected readonly subfolders = computed(() => {
    const p = this.place();
    const folders = this.data()?.folders ?? [];
    if (p === 'all') return folders.filter((f) => f.parentId === null && f.kind !== 'Assets');
    return this.current() ? folders.filter((f) => f.parentId === p) : [];
  });

  /** Types present in the Drive, for the filter. */
  protected readonly kinds = computed(() => [...new Set((this.data()?.files ?? []).map((f) => fileKind(f.name)))].sort());

  /** Files of the current place after filter and sort, grouped (Assets by ticket or date). */
  protected readonly groups = computed<Group[]>(() => {
    const p = this.place();
    const all = this.data()?.files ?? [];
    let files =
      p === 'trash'
        ? all.filter((f) => f.deletedAt)
        : all.filter((f) => !f.deletedAt && (p === 'all' || f.folderId === (p === 'assets' ? this.assetsId() : p)));
    if (this.kind()) files = files.filter((f) => fileKind(f.name) === this.kind());
    const s = this.sort();
    files = [...files].sort((a, b) =>
      s === 'name' ? a.name.localeCompare(b.name) : s === 'size' ? b.size - a.size : b.createdAt.localeCompare(a.createdAt),
    );
    if (!files.length) return [];
    if (p !== 'assets') return [{ label: '', files }];
    const groups = new Map<string, DriveFile[]>();
    for (const f of files) {
      const labels = this.assetsBy() === 'date' ? [new Date(f.createdAt).toLocaleDateString('en-GB', { day: 'numeric', month: 'short', year: 'numeric' })] : this.uniqueTickets(f.usedIn).map((u) => `${u.key} ${u.title}`);
      for (const l of labels.length ? labels : ['Not used in a ticket']) groups.set(l, [...(groups.get(l) ?? []), f]);
    }
    return [...groups].map(([label, list]) => ({ label, files: list }));
  });

  /** The file in the details panel. */
  protected readonly selected = computed(() => this.data()?.files.find((f) => f.id === this.selectedId()) ?? null);

  /** Loads the project and its Drive when the route id changes. */
  constructor() {
    effect(() => {
      const id = this.id();
      void this.start(id);
    });
  }

  /**
   * True when the user may rename, move or delete an item: its owner (with upload rights) or file.delete.any.
   * @param ownerId Who uploaded or made it.
   */
  protected canChange(ownerId: string): boolean {
    return this.perms().includes('file.delete.any') || (ownerId === this.auth.me()?.userId && this.canUpload());
  }

  /**
   * Same-origin link to a file (redirects to a 5-minute storage link).
   * @param f The file.
   * @param download True to save it.
   */
  protected url(f: DriveFile, download = false): string {
    return this.api.contentUrl(this.id(), f.id, download);
  }

  /**
   * Small preview of an image file.
   * @param f The file.
   */
  protected thumb(f: DriveFile): string {
    return this.api.contentUrl(this.id(), f.id, false, true);
  }

  /**
   * One entry per ticket (a file on a ticket and one of its comments counts once).
   * @param used The file's links.
   */
  protected uniqueTickets(used: UsedIn[]): UsedIn[] {
    return used.filter((u, i) => used.findIndex((x) => x.ticketId === u.ticketId) === i);
  }

  /**
   * "PRJ-1, PRJ-4" for the delete warning.
   * @param used The file's links.
   */
  protected ticketKeys(used: UsedIn[]): string {
    return this.uniqueTickets(used).map((u) => u.key).join(', ');
  }

  /**
   * Files directly in a folder (live ones).
   * @param folderId The folder.
   */
  protected countIn(folderId: string): number {
    return (this.data()?.files ?? []).filter((f) => f.folderId === folderId && !f.deletedAt).length;
  }

  /**
   * Opens a place and closes the details panel.
   * @param place Where to go.
   */
  protected go(place: Place): void {
    this.place.set(place);
    this.selectedId.set(null);
    this.newFolder.set(null);
  }

  /**
   * Shows a file's details.
   * @param f The file.
   */
  protected select(f: DriveFile): void {
    this.selectedId.set(f.id);
    this.renaming.set(false);
    this.warn.set(null);
  }

  /** Reloads folders and files. */
  protected async load(): Promise<void> {
    try {
      this.data.set(await this.api.list(this.id()));
    } catch (e) {
      this.error.set(problem(e).title);
    }
  }

  /**
   * Makes a folder (or a dated folder) in the current place.
   * @param dated True for "{today} {title}".
   * @param name Name or title.
   */
  protected async createFolder(dated: boolean, name: string): Promise<void> {
    this.busy.set(true);
    try {
      const f = await this.api.createFolder(this.id(), { name, parentId: this.current()?.id ?? null, dated });
      this.newFolder.set(null);
      await this.load();
      this.go(f.id);
    } catch (e) {
      this.toasts.show(problem(e).title);
    } finally {
      this.busy.set(false);
    }
  }

  /**
   * Renames a folder.
   * @param f The folder.
   */
  protected async renameFolder(f: DriveFolder): Promise<void> {
    const ask: AskData = { title: 'Rename folder', confirm: 'Rename', value: f.name, label: 'Folder name' };
    const name = await firstValueFrom(this.overlays.openDialog<string | true, AskData, AskDialog>(AskDialog, ask, 'Rename folder').closed);
    if (typeof name !== 'string' || name === f.name) return;
    await this.act(() => this.api.moveFolder(this.id(), f.id, { name }), 'Folder renamed.');
  }

  /**
   * Moves a folder under another one or to the top level.
   * @param f The folder.
   * @param to Folder id or "root".
   */
  protected async moveFolder(f: DriveFolder, to: string): Promise<void> {
    if (!to) return;
    await this.act(() => this.api.moveFolder(this.id(), f.id, to === 'root' ? { toRoot: true } : { folderId: to }), 'Folder moved.');
  }

  /**
   * Deletes an empty folder.
   * @param f The folder.
   */
  protected async deleteFolder(f: DriveFolder): Promise<void> {
    const parent = f.parentId ?? 'all';
    if (await this.act(() => this.api.deleteFolder(this.id(), f.id), 'Folder deleted.')) this.go(parent);
  }

  /**
   * Renames a file (keeps its extension).
   * @param f The file.
   * @param name New name.
   */
  protected async rename(f: DriveFile, name: string): Promise<void> {
    if (await this.act(() => this.api.moveFile(this.id(), f.id, { name }), 'File renamed.')) this.renaming.set(false);
  }

  /**
   * Moves a file to a folder or the top level.
   * @param f The file.
   * @param to Folder id or "root".
   */
  protected async move(f: DriveFile, to: string): Promise<void> {
    if (!to) return;
    await this.act(() => this.api.moveFile(this.id(), f.id, to === 'root' ? { toRoot: true } : { folderId: to }), 'File moved.');
  }

  /**
   * Moves a file to the trash. A file used in tickets shows the list first (FR-17.6).
   * @param f The file.
   * @param confirm True after the warning.
   */
  protected async remove(f: DriveFile, confirm: boolean): Promise<void> {
    try {
      await this.api.remove(this.id(), f.id, confirm);
      this.warn.set(null);
      this.selectedId.set(null);
      this.toasts.show(`${f.name} moved to the trash.`);
      await this.load();
    } catch (e) {
      const p = problem(e);
      const usedIn = (e as { error?: { usedIn?: UsedIn[] } }).error?.usedIn;
      if (p.status === 409 && usedIn) this.warn.set(usedIn);
      else this.toasts.show(p.title);
    }
  }

  /**
   * Brings a file back from the trash.
   * @param f The file.
   */
  protected async restore(f: DriveFile): Promise<void> {
    if (await this.act(() => this.api.restore(this.id(), f.id), `${f.name} restored.`)) this.selectedId.set(null);
  }

  /**
   * Runs a change, reloads and shows a toast; false when it failed.
   * @param call The API call.
   * @param done Toast text on success.
   */
  private async act(call: () => Promise<unknown>, done: string): Promise<boolean> {
    try {
      await call();
      this.toasts.show(done);
      await this.load();
      return true;
    } catch (e) {
      this.toasts.show(problem(e).title);
      return false;
    }
  }

  /**
   * Loads the project, then its Drive.
   * @param id The project.
   */
  private async start(id: string): Promise<void> {
    this.go('all');
    this.data.set(null);
    try {
      this.project.set(await this.projects.get(id));
      localStorage.setItem(LAST_PROJECT_KEY, id);
      await this.load();
    } catch (e) {
      this.error.set(problem(e).status === 404 ? 'This project doesn’t exist or you don’t have access.' : problem(e).title);
    }
  }
}
