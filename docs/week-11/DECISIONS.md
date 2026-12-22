# Week 11 decisions

reviewed: false

## Task 0: Week 10 follow-ups
| # | What | Why | How to undo |
|---|---|---|---|
| 1 | Each GitHub automation rule has a **target status** (`pr_opened_status_id`, `pr_merged_status_id`, `branch_status_id` on `git_automation`). With no pick, the default is the status named "In review" / "Ready for QA" / the QA "back to work" status. If neither a pick nor a default exists, the rule shows **"Not set: this rule does nothing"** and the rule is skipped. A picked status that is later deleted falls back to the default. | Week 10 #23: custom workflows had rules that silently did nothing. | Drop the 3 columns; `GitAutomation.Targets` back to names only. |
| 2 | Only status ids of the same project are accepted (`400 status`). | A rule must never move a ticket into another project's status. | `GitEndpoints.SetAutomation`. |
| 3 | **One email sender** through `pg_try_advisory_xact_lock(0x454D41494C51)` held for one send round. A second replica that can't get the lock sends nothing that round. | Week 10 #9 (shortcut: one replica assumed). Advisory lock needs no new table and frees itself when the transaction ends or the process dies. | `EmailQueue.RunOnceAsync`: remove the transaction + lock. |
| 4 | The lock test was added to `Week10EmailQueueTests.cs` (it tests the same class) and the target-status test to `Week10GitTests.cs`. | One test file per area. | n/a |
| 5 | The Task 0 commit has the code; its 3 columns are in the Tickets migration `Week11SearchViews` (Task 2 commit), because one migration per module per week. Check out both commits together. | Fewer migrations to apply. | n/a |

## Task 1: Global search (FR-11.1, 11.3, 17.10)
| # | What | Why | How to undo |
|---|---|---|---|
| 6 | **Deviation:** no separate search index fed by the outbox. Each module's own table has a **generated, stored `tsvector` column + GIN index** (tickets: title A, description B; comments: body C; files: name with `._-` as spaces, `simple` config). Projects and people use name/key/email prefix + trigram. | A generated column is updated by Postgres in the same write, so it can't drift and needs **no nightly rebuild** (the plan's drift test doesn't apply). No cross-module table. | Drop the `search` columns (migrations `Week11Search` / `Week11SearchViews`). |
| 7 | Each module implements `ISearchSource` (Platform). `GET /api/search` (Projects module) computes the **visible project ids** with the same `Permissions.ForProject` rule as everything else, and every source filters with `project_id = ANY(@ids)` **inside the SQL**, next to the global OrgId filter. A guest's visible set is only invited projects; archived projects only with `archived=true`; people for a guest are only members of their visible projects. | Owner instruction: permission filtering inside the search SQL. | `SearchEndpoints.cs`. |
| 8 | Private to-dos are not searched at all (no source). | Plan rule. | n/a |
| 9 | Ranking: an exact key (`PRJ-12`) is resolved through the project key lookup and scores 1000; then title matches (+10), then `ts_rank` + a recency bonus (30 days) + assigned to me. Comments come back as **their own group** (weighted 0.4), not folded into the ticket's score. | The key isn't stored on the ticket row; a separate group shows *why* a ticket matched. | `TicketSearch.cs`, `Search.cs`. |
| 10 | `pg_trgm` migration is guarded (`EXCEPTION WHEN OTHERS → NOTICE`). Search checks `pg_extension` once at startup; without it, it logs a warning and uses prefix matching only. | Azure needs the owner to allow the extension; a deploy must not fail before that. | `Week11Trigram` migration. |
| 11 | Palette: 200 ms debounce, `switchMap` cancels the older request, 5 hits per group, "See all results", Recent (8 in `localStorage`, this browser only), quick actions "Create ticket" and "Go to project…". People hits have **no page yet** (Week 12 people directory); they show but don't open. | Plan; people pages are Week 12. | `search-palette.ts`. |

## Task 2: Views and saved filters (FR-5.1, 5.3, 5.4, 11.2)
| # | What | Why | How to undo |
|---|---|---|---|
| 12 | One filter model in the URL (`status, assignee (id/none/me), type, priority, label, sprint, milestone, field, dueFrom, dueTo, blocked, pr, q`) read the same way by the client (`ticket-filter.ts`) and the server (`TicketFilter.cs`, used by saved-view links and CSV export). Each filter is **single-select** for now. | One model, shareable links. Multi-select is "later". | n/a |
| 13 | Sprint in the URL: none = the **active sprint** (old board default), `all` = every ticket, `none` = backlog. | Keeps the old board behaviour as the default. | `matches()`. |
| 14 | Swimlanes: none / assignee / priority / epic, collapsible. A column header turns red when the column's **total across lanes** is over its WIP limit; in a lane the header shows "lane of total". Dragging across lanes changes **only the status**, not the assignee/priority/epic. | WIP limits are per column, not per lane. Changing the assignee by drag is easy to do by accident. | `project-board.html`. |
| 15 | Table: sort, resize (pointer and arrow keys, widths in `localStorage`), column chooser incl. custom fields (columns in the URL `cols`), inline edit with the same permissions as the panel, **CSV export** on the server with the same filter; every cell starting with `= + - @ tab CR` gets a `'` prefix (formula injection). | Plan; CSV opened in Excel is a known attack path. | `ViewEndpoints.cs`. |
| 16 | Calendar: month and week, drag to change the due date (only with `ticket.edit`; server checks too), agenda list on phones. | Plan. | `ticket-calendar.ts`. |
| 17 | Timeline: new optional **Start date** on tickets (panel field; must be on or before the due date). A ticket with no start date starts at its sprint's start; with only one date it's a dot. Epics roll up from children; milestone diamonds; blocked-by arrows. **Read-only (no drag)**: drag on the timeline is "later". | Plan. | `ticket-timeline.ts`. |
| 18 | Saved views: private or shared. **Sharing needs `ticket.create`** (Developer and up), so a Viewer can save private views only. `POST /views` was added to `ViewerMayWrite` in `EndpointWalkTests` with the reason ("personal state like star and watch"); sharing as a Viewer is still refused and tested in `Week11AccessTests`. | A private view is personal, like a star. The walk test still checks every other route. | Remove `/views` from `ViewerMayWrite` and require `ticket.create` for all saves. |
| 19 | A saved-view link the user can't open (project not visible, another user's private view, missing) answers **404 with the same body as a missing view** (no count, no name, no title). The UI shows an empty list. | Plan said "empty list"; a 404 leaks nothing and matches the codebase rule (inaccessible = not found). | `ViewEndpoints.ViewTickets`. |
| 20 | Phones: Board, List and Calendar tabs. Table and Timeline tabs are hidden; a direct link shows "Open on a larger screen" with List / Calendar buttons. | Plan "mobile shows only list and calendar"; the Board already had a 390 px canvas board, so it stays. | `.wide-only` in `project-board.scss`. |

## Task 3: Drive leftovers (FR-17.5, 17.7, 17.9)
| # | What | Why | How to undo |
|---|---|---|---|
| 21 | **From Drive**: a picker in the ticket's attachment area (search by name, folder shown per row; files already on the ticket are left out). `POST …/attachments/from-drive {fileId}` links the same file (no copy); the file must be in the same project, confirmed and not in the trash; linking twice changes nothing. | Plan. | `DriveEndpoints.cs`, `attachments.ts`. |
| 22 | Removing the **last** ticket link of a Drive file that lives in a normal folder no longer trashes it; only files in the Assets folder (uploaded to a ticket) are trashed with their last link. | Unlinking from a ticket must never delete a Drive document. | `DriveEndpoints.Unlink`. |
| 23 | Preview: images in a lightbox, PDFs in an `<iframe>` (the browser's own viewer, **no PDF.js**) on screens wider than 767 px; phones and Ctrl/Cmd-click open a new tab; other types download. The content link is the existing 5-minute read link, served inline only for images/PDF (`FileTypes.IsInline`). The same preview opens from the Drive details panel. | Plan. | `file-preview.ts`. |
| 24 | CSP `frame-src 'self' {storage}`: only the storage host from config (filled by `Program.SpaHeaders`, same as `img-src`). | Plan. | `staticwebapp.config.json`. |
| 25 | File size limit stays **25 MB** (`Plans.MaxFileBytes`). | Plan default until the owner decides on 100 MB. | One constant. |
| 26 | **Malware scanning not built (launch decision).** Defender for Storage malware scanning is paid. Until the owner decides: blocked file types, `nosniff`, and download (`attachment`) for everything except images and PDFs stay in place. | Plan. | n/a |

## Canvas
| # | What | Why | How to undo |
|---|---|---|---|
| 27 | **New screens without a canvas board:** Ctrl+K palette, Search page, view switcher + saved views menu, swimlane headers, table view, calendar view, timeline view, "Open on a larger screen" note, From Drive picker, file preview dialog, automation target selects. Built from existing card / segmented control / menu / dialog patterns and tokens. | Plan asks for the list. | n/a |
| 28 | The header search field is now a button that opens the palette (shows "Ctrl K" / "⌘ K"; icon only on phones). | One search entry point. | `shell.html`. |
