# Week 11 build plan: search, views, saved filters, Drive leftovers
Phase 3 Develop · Starts after the Week 10 PR is merged · about 3 h/day
Mode: autonomous · Owner review: once at the end (PR)

**Goal of the week.**
- Ctrl+K finds anything a user is allowed to see: tickets, projects, people, comments, file names (FR-11, FR-17.10).
- Tickets can be seen as a board with swimlanes, a table, a calendar or a timeline, and any filter can be saved and shared by link (FR-5.1, 5.3, 5.4).
- Drive gets "attach from Drive" and PDF preview (FR-17.5, 17.7).

**Read first:** `CLAUDE.md`, `docs/week-10/REPORT.md` + DECISIONS, `REMAINING-DEVELOPMENT.md` (Week 11 rows), and the canvas Search board (desktop + mobile).

**Branch:** `week-11` from `main`. Add its push rule.

**Testing (owner's rule):** this week's test files + `Smoke.Security`. Search is a permission risk, so its access cases go into `Smoke.Security`.

---

## Task 0: Week 10 follow-ups
- **Automation with custom workflows (DECISIONS #23).** Today the rules only work when the status names match, so projects with renamed statuses get nothing.
  - In the Integrations tab, each rule gets a **target status dropdown** ("PR opened → [status]", "PR merged → [status]").
  - The default is the status with the matching name or category, and it can be changed by the PM.
  - A rule with no target is shown as "Not set", never skipped silently.
- **Email queue (#9):** a guard so that only one worker replica sends emails, using a PostgreSQL advisory lock. That keeps the limit right if we ever scale.

## Task 1: Global search (FR-11.1, 11.3, 17.10)
- **Engine:** PostgreSQL full-text search with weighted `tsvector` columns and GIN indexes:
  - ticket key and title = A, description = B, comments = C
  - project names, people names and emails, file names
- `pg_trgm` for typo-tolerant names and keys. It needs the owner to allow it on Azure (see Owner actions). Without it, fall back to prefix search and log that.
- **Permissions in SQL, not after the query.**
  - Results only from projects the user can access, in their own org.
  - Never private to-dos.
  - Guests see only invited projects.
  - Archived projects show only with the "Include archived" toggle.
- **Ranking:**
  - an exact key (`PRJ-12`) comes first
  - then title matches
  - then more recent and assigned-to-me items rank higher
- **Ctrl+K palette** (Cmd+K on Mac, search icon on phones per canvas):
  - results grouped by type, with keyboard navigation
  - recent items when empty
  - quick actions ("Create ticket", "Go to project…")
  - debounced at 200 ms, cancels stale requests
- **Full Search page:** filters by type, project and date, and it replaces the "coming soon" page.
- Keep the index current through the outbox events. A nightly job rebuilds anything that drifted.

## Task 2: Views and saved filters (FR-5.1, 5.3, 5.4, 11.2)
- **One filter model** shared by board, list, table, calendar and timeline: status, assignee, type, priority, label, sprint, milestone, custom fields, due date range, "blocked only", "has open PR". It is encoded in the URL query, so every view is a link.
- **Board swimlanes:** none, assignee, priority or epic, with collapsible lanes. WIP limits come from the Workflow tab (exists), and the column header turns red when a column is over its limit.
- **Table view:** sortable, resizable columns, choose columns (including custom fields), inline edit for status, assignee, priority and due date, CSV export of the current filter (permission-safe).
- **Calendar view:** month and week, tickets on their due date, milestones as markers, drag to change the due date (permission-checked).
- **Timeline (Gantt-lite):**
  - Bars run from an optional new **Start date** field to the due date. Tickets without a start date use the sprint start, or show as a point on the due date.
  - Epics roll up their children, milestones show as diamonds, and "blocked by" links show as arrows.
  - Read-only drag is out for now (log it).
- **Saved views:** name, view type, filter, columns or swimlane. Each is **Private** or **Shared with project**.
  - Shared views appear in a project's view list.
  - Opening a link to a view never shows tickets the user can't see.
- Mobile: list and calendar (agenda) only. Table and timeline say "Open on a larger screen".

## Task 3: Drive leftovers (FR-17.5, 17.7, 17.9)
- **Attach from Drive:** the ticket attachment area gets "From Drive", a picker with search and folders. It links the same file (no copy) and adds the ticket to "Used in". One file can link to many tickets.
- **Preview:**
  - Images open in a lightbox.
  - **PDFs** open inline in the browser's own viewer, through a short-lived read link with `Content-Disposition: inline`. No PDF.js package.
  - The CSP `frame-src` allows only the storage host from config.
  - Other files download.
  - On phones, open in a new tab.
- **File size limit:** keep **25 MB** unless the owner says 100 MB (FR-17.9 proposed it). It's one config value either way. Uploads go straight to Blob storage, so a bigger limit doesn't affect the server.
- **Malware scan:** not built. Log it as a launch decision: Defender for Storage malware scanning is paid. Until then, keep the blocked types, `nosniff` and attachment-only downloads.

## Required tests (this week's files)
| Case | Expected |
|---|---|
| Search ranking (main) | Query `PRJ-12` → ticket PRJ-12 first; query `login bug` → tickets with both words in the title before description-only matches |
| Search security | Org B user, Guest not invited to WEB, and Viewer of archived project (toggle off) → no results from those; private to-dos never returned |
| Saved view link (security) | Developer opens a shared view link that filters project ABC where they have no access → empty list, no 500, no leak in counts |
| Calendar drag (edge) | Viewer drags a ticket → 403, the date doesn't change |
| Attach from Drive (main) | Link one Drive file to PRJ-1 and PRJ-2 → one blob, "Used in" = 2 tickets; removing from PRJ-1 → "Used in" = 1 |

Append to `docs/TEST-PLAN.md` (Milestone 3):
- typo search with and without pg_trgm
- index drift rebuild
- comment search after the comment is deleted
- swimlanes with 500 tickets
- WIP limit edges
- table CSV export permissions
- timeline without start dates
- calendar across time zones
- PDF preview on iPhone Safari
- palette keyboard-only use (a11y)

## Checks and handover
- Fast checks + this week's test files + `Smoke.Security`.
- UI check (light/dark, 390 px): Ctrl+K palette, Search page, swimlanes, table, calendar, timeline, saved views menu, "From Drive" picker, PDF preview.
- New screens without canvas boards: list them in REPORT.
- `docs/week-11/REPORT.md`. Push `week-11` and open the PR "Week 11: search, views, saved filters, Drive".

## Not in Week 11
Search inside document contents (AI phase), query language (later per FR-11.2), people/admin/workload (Week 12), insights/onboarding/theming (Week 13). Billing comes last.

## Owner actions
- **Allow `pg_trgm` on Azure:** PostgreSQL server → Server parameters → `azure.extensions`, add `PG_TRGM`, save. No restart is needed for this parameter, but check the portal note.
- **Decide the file size limit:** 25 MB (now) or 100 MB.
- **Malware scanning:** decide before the paid launch whether to pay for Defender for Storage scanning, or ship without it.
- Still open from Week 10: create the GitHub App + 6 secrets, set the email queue limits to your provider's real limits (and move off the Azure-managed email domain), deploy Week 10 with its 3 migrations.

## Prompt to start Claude Code
> Read CLAUDE.md, docs/week-11/PLAN.md, REMAINING-DEVELOPMENT.md and last week's REPORT.md/DECISIONS.md. Create branch `week-11` and add its push rule. Do Task 0, then Tasks 1 to 3 without stopping. Put permission filtering inside the search SQL. Add no runtime package (no PDF.js). Build the required tests as in the table. Run only this week's test files + Smoke.Security. Log decisions, write REPORT.md, push and open one PR. Do not deploy.
