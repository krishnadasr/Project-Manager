# Week 11 report: search, views, saved filters, Drive (22 Dec 2026)

reviewed: false · Branch `week-11` · Not deployed

## Done
- **Task 0**: each GitHub automation rule has a target status picker (default by name, "Not set" warning when nothing fits). The email queue sends from one replica only (Postgres advisory lock).
- **Task 1 FR-11.1/11.3/17.10**: global search over tickets (key, title, description), comments, projects, people and file names. Postgres full-text search with `pg_trgm` and a prefix fallback. Permissions are filtered inside the SQL (visible project ids), guests see only invited projects, archived projects need the toggle, and private to-dos are never searched. Ctrl+K palette (debounced, stale requests cancelled, grouped, keyboard, recent items, quick actions) and a Search page (type, project, date, archived).
- **Task 2 FR-5.1/5.3/5.4/11.2**: one URL filter model; board swimlanes (assignee, priority, epic) that fold, with red over-WIP headers; Table (sort, resize, columns, inline edit, CSV export); Calendar (month and week, drag to change the due date); Timeline (new Start date field, sprint fallback, epic roll-up, milestones, blocked-by arrows); saved views (private or shared). Phones get Board, List and Calendar.
- **Task 3 FR-17.5/17.7/17.9**: attach from Drive (link, no copy, "Used in"); preview (image lightbox, PDF inline with the browser's viewer, CSP `frame-src` = storage host, other files download, phones open a new tab); 25 MB limit kept.

## Checks
| Check | Result |
|---|---|
| `dotnet build` api | 0 errors, 0 warnings |
| `Smoke.Security` | 44/44 pass (new `Week11AccessTests`; the endpoint walk covers the new routes) |
| Tickets (`Week11SearchViewsTests`, `Week10GitTests`) | 8/8 · Files `Week11AttachFromDriveTests` 1/1 · Notifications `Week10EmailQueueTests` 3/3 |
| `ng test`: board, drive, search, tickets, integrations-tab | 23/23 pass |
| `npm run lint` / `ng build` | pass / 409.7 kB raw, **111.4 kB gzip** (+1.9 kB) |
| UI check | Palette, Search page, swimlanes, table, calendar, timeline, From Drive picker and PDF preview checked in the browser, dark and light, desktop and 390 px. Fixed: table header and title buttons styling, timeline row labels (global `.label` clash), palette overflow, lane counts, phone view tabs, search type tabs, missing Start date field. |

The required tests were built as the plan table lists them. Saved-view link: the plan said "empty list", but the API answers 404, which leaks nothing (#19).

## Decisions
28 entries in `DECISIONS.md`. Deliberate deviation: **generated `tsvector` columns instead of an outbox-fed index**, so there's no drift and no nightly rebuild (#6). Viewers may save private views (#18). New screens with no canvas board are listed in #27.

## Placeholders / shortcuts
- People search hits have no page to open until the Week 12 people directory.
- Filters are single-select; the timeline has no drag; recent palette items stay in this browser only.
- Malware scanning isn't built (#26).

## Needs you
- **Allow `pg_trgm` on Azure**: Server parameters → `azure.extensions` → add `PG_TRGM`. Until then, typo search falls back to prefix matching, with a warning in the log.
- Decide on the **file size limit** (25 MB now, or 100 MB) and on **malware scanning** (Defender for Storage, paid) before the paid launch.
- When you deploy, apply these migrations: Projects `Week11Trigram`, Comments `Week11Search`, Files `Week11Search`, Tickets `Week11SearchViews` (plus Week 10's three, which are still open).
- Still open from Week 10: the GitHub App and its 6 secrets, and the email queue limits.
- Run `graphify update .` (new endpoints, sources and migrations).

## Next week (12)
People directory and admin, workload (per the build plan).
