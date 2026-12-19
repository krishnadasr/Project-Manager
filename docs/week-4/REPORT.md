# Week 4 report (19 Dec 2026)

reviewed: false

## Done
- **Task 0 Follow-ups**: no PR comments open. Burndown "today" now uses the **project's time zone** (new Time zone field in General settings; default Asia/Kolkata; new projects take the creator's zone). Not deployed.
- **Task 1 Blob storage (FR-17)**: Files module, Azurite in Docker Compose. Browser uploads straight to Blob with a 5-minute, one-blob, create-only link; the API only signs and confirms. 5-minute read links after a permission check. 25 MB limit, blocked types, quota per plan (Free 2 GB, Pro 50 GB). Cleanup of 24 h unconfirmed uploads and 30-day trash.
- **Task 2 Attachments (FR-4, FR-6)**: drop zone, paste image, Files and Camera, thumbnails, progress and cancel in the ticket panel, the full ticket page, Create ticket and comments. Each file is one row plus a link; it shows in Assets as the same file. Removing an attachment removes only the link.
- **Task 3 Drive (FR-17)**: folder tree, list/grid, breadcrumbs, upload, folder, dated folder (`2026-12-19 Sprint review`), rename, move, trash, restore. Assets is read-only with "Used in" tickets. Deleting a file used in tickets lists them and needs a confirm. Permissions are checked on the server. Drive is in the nav and on the More page.
- **Task 4 Storage**: usage bar on Admin → Users and roles; a clear message when an upload would go over the quota.

## Checks (all pass)
- Build, lint and `ng build` (initial 120.0 KB gzip). CSP check passes.
- `Smoke.Security` 17, including the new `FileAccessTests`: org B → 404 with no link; Viewer upload → 403.
- This week's tests:
  - `ProjectTimeZoneTests` 2
  - `DriveTests` 2: the main case, and the edge case at 2047 of 2048 MB → 413 with nothing stored
  - `drive.spec.ts` 2
- Real local run against Azurite: SAS → browser PUT (201) → confirm → file in Assets with "Used in" PRJ-1.
- UI check of the Drive, ticket attachments, the dated folder, the storage bar and the More row in light and dark, desktop and 390 px, with no sideways scroll.

## Decisions
#1–#30 are in `DECISIONS.md`. Worth a look:
- #5: new package `Azure.Storage.Blobs`. Please confirm.
- #7–#8: the quota comes from FR-17.9 (2 GB Free), so the edge test uses 2047 of 2048 MB.
- #10: Blob can't send nosniff, so this is covered in other ways.
- #12: Team Leads can't delete others' files (the plan's rule, not FR-17.8).
- #20: small differences from the Drive canvas.

## Blockers (need the owner)
1. An Azure Storage account and the `Storage__ConnectionString` secret (`LAUNCH-CHECKLIST.md` §2, step 8). Until then, uploads answer 503 in the cloud.
2. Carried over: the other Azure resources, an email provider, and your "go" to deploy.

## Placeholders
- Resized thumbnails (the full image loads instead).
- Multi-select, "Link to ticket", and status on "Used in" cards.
- Folder rename uses a browser prompt.
- Malware scanning, versions, Office previews, external sharing.

## Test phase
Deferred cases are in `docs/TEST-PLAN.md` under "Week 4". They include:
- 2 links → 1, and 0 links → trash.
- 25 MB ± 1 byte.
- Blocked types.
- 24 h and 30-day cleanup.
- Assets rename refused.
- Dated folders in another time zone.

## Not checked
- Real Azure Storage.
- Real phones (camera).
- Full suites.

## Next
Run `graphify update .` (new module, endpoints and migrations). Go-live check on 30 Dec, beta on 31 Dec.
