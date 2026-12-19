# Week 4 build plan: attachments and Project Drive
Phase 3 Develop · Starts now (beta deploy runs in parallel when the owner says go) · about 3 h/day
Mode: autonomous · Owner review: once, at the end (PR)

**Goal of the week.** Files work end to end: attach files to tickets and comments, and every project has one Drive with folders, dated folders and an automatic **Assets** folder that links ticket attachments (same file, not a copy) with "Used in" links back to the tickets (FR-17). Stays inside the $0 setup.

Read first: `CLAUDE.md`, `docs/week-3/REPORT.md` and `DECISIONS.md`, `LAUNCH-CHECKLIST.md` §2 ($0 shape). Branch: `week-4` from `main` (after the Week 3 PR is merged). Add `week-4` to `.claude/settings.json` push rules (Week 3 skipped this, DECISIONS #8).

Testing (owner's rule): only this week's test files + `Smoke.Security`. File access is a security area, so its permission/tenant cases go into `Smoke.Security`.

---

## Task 0: Week 3 follow-ups and beta deploy support
- Read PR comments, fix open items.
- **Burndown day boundary:** use the project's time zone (default the org owner's, e.g. Asia/Kolkata) instead of UTC days (DECISIONS #14). Add a `TimeZone` field to project General settings if not there.
- If the owner says go: follow `LAUNCH-CHECKLIST.md` §2, then run the existing E2E flow once against the deployed URL (the deploy shape changed after the Milestone 1 pass, so this is the one re-check it needs).

## Task 1: Storage foundation
- Azure Blob Storage (Standard, LRS, hot; free 5 GB for 12 months on the free account), Azurite in Docker Compose for local.
- **Uploads go straight from the browser to Blob** with a short-lived, single-blob, write-only SAS (5 min); the API only issues the SAS and confirms. Downloads use a read SAS (5 min) issued after a permission check. Keeps the Container App's CPU (our free hours) out of file traffic.
- One container per environment, blob path `org/{orgId}/project/{projectId}/{fileId}`. Never trust the client's file name or type for the path.
- Limits from one config: max file 25 MB, blocked types (executables, scripts, `.html`, `.svg` served inline), per-org storage quota by plan (Free value from the requirements doc FR-17 if set; otherwise 1 GB and log it in DECISIONS).
- Serve with `Content-Disposition: attachment` except images and PDF previews; `X-Content-Type-Options: nosniff`.
- Worker job: delete blobs whose upload was never confirmed after 24 h, and blobs with zero references after 30 days in trash.

## Task 2: Ticket and comment attachments (FR-4, FR-6)
- Drop zone + paste image in the ticket side panel, full page, Create ticket dialog and comments; thumbnails for images, icons for others; progress and cancel.
- Mobile: attach from camera or files on Create ticket and Ticket screens.
- Each upload creates one `File` row and a `FileLink` (ticket or comment). It also appears in the project Drive's **Assets** folder (a link, not a copy).
- Removing an attachment removes the link only; the file stays in Assets while any link remains.

## Task 3: Project Drive (FR-17)
- Drive screen per the canvas (desktop + mobile): folder tree, grid/list view, breadcrumbs, upload, new folder, **new dated folder** (named from the project date format, e.g. `2027-01-12`), rename, move, delete to trash, restore.
- **Assets** folder is system-made, read-only structure (no rename/delete); each file shows **"Used in"** chips linking to its tickets.
- Deleting a file that is used in tickets warns with the list and removes it from those tickets only after confirm.
- Permissions: Viewer and Guest can view/download in projects they can see; Developer/Tester/Team Lead/PM can upload; delete = uploader or PM. Server-checked.
- Add Drive to the More page (closes the placeholder from Week 3).

## Task 4: Storage usage
- Org storage usage bar in Admin (used vs plan quota) and a clear message when an upload would exceed the quota.

## Required tests (values to compute with code before writing)
Smoke tests built this week (main + edge):

| Case | Input | Expected |
|---|---|---|
| Main | Upload 2 MB image to ticket PRJ-1 | File in ticket + in Assets, "Used in" = PRJ-1 |
| Edge | Org at 1023 MB of a 1024 MB quota uploads 2 MB | Rejected before SAS is issued, nothing stored |
| Security | User of org B asks for a read SAS for org A's file | 404, no SAS |
| Security | Viewer asks for an upload SAS | 403 |

Append to `docs/TEST-PLAN.md` for Milestone 2: same file linked to 2 tickets then removed from one (stays, "Used in" = 1 ticket), removed from both (moves to trash after 0 links), 25 MB exactly (allowed) vs 25 MB + 1 byte (rejected), blocked types, unconfirmed upload cleanup after 24 h, trash purge after 30 days, rename/move inside Assets refused, dated-folder names in another time zone.

## Checks and handover
- Fast checks + this week's test files + Smoke.Security. UI check of Drive, attachment areas and the storage bar (light/dark, 390 px).
- `docs/week-4/REPORT.md`, push `week-4`, PR "Week 4: attachments and Project Drive".

## Not in Week 4
Malware scanning (paid; Milestone 2 decision), file versioning, previews for Office files, sharing files outside the org, health score, time tracking, Fields tab (Week 5).

## Owner actions this week
- Deploy prerequisites from `LAUNCH-CHECKLIST.md` §2 (Azure free account and resources, GHCR read token, email sender) and the "go".
- Create a Storage account in the same resource group when Task 1 needs it (Claude Code will say when).
- Collect the first beta feedback.

## Prompt to start Claude Code
> Read CLAUDE.md, docs/week-4/PLAN.md and last week's REPORT.md/DECISIONS.md. Create branch `week-4` and add its push rule. Do Tasks 0 to 4 without stopping. Run only this week's test files + Smoke.Security; compute required-test values with code first. Do not deploy unless I say go. Log decisions, write REPORT.md, push and open one PR.
