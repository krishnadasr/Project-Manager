# Test plan: deferred to milestone passes

During the week only the main case and one edge case per feature run (see CLAUDE.md Testing rules). Everything below runs at the milestone (29 Dec for v0.1).

## Week 1 · Task 1 Foundations

### Tenant filter and write guard (backend)
- Covered weekly: org A can't read org B's data; org A can't write into org B; no tenant sees nothing and can't write (`Smoke.Security`).
- Update or delete of an entity whose `OrgId` was changed in memory → blocked.
- Raw SQL / `FromSql` paths still apply the filter (or are reviewed by hand).
- `IgnoreQueryFilters()` is never used outside admin/system code (grep check).
- Every new module's DbContext inherits `ModuleDbContext` (architecture test).
- The filter still applies with two modules and two schemas in one request.

### Outbox
- Covered weekly: the message commits with the change; a rollback leaves no message; the processor marks messages processed once.
- Two workers at once never process the same message (`SKIP LOCKED`).
- The worker starts before the migrations ran: it logs an error and recovers on the next poll (seen manually 18 Dec).
- A large backlog drains in batches of 50 without holding long locks.
- Payload JSON round-trips for every event type.

### Frontend shell and tokens
- Pre-paint: no light flash when dark is saved; no flash when the OS is dark and nothing is saved.
- Glass at 0, 60 and 100 for cards and buttons: matches the canvas at the defaults; fully solid at 0.
- `prefers-reduced-transparency` forces glass to 0 in both themes.
- Theme toggle stays in sync across two open tabs (storage event: not built yet).
- Keyboard: skip link, nav order, visible focus on every control, menu arrow keys, dialog focus trap and focus return, Escape closes overlays.
- Screen reader: toasts are announced; icon buttons have labels; `aria-current` on the active nav item.
- 390 px: every placeholder route; tab bar safe-area inset on iOS; no horizontal scroll.
- PWA: installable, offline shell loads, a service worker update is picked up.
- Performance: initial JS < 250 KB gzip (80 KB on 18 Dec); LCP < 2.5 s on 4G (Lighthouse).
- Cross-browser: Safari backdrop-filter, Firefox `color-mix` / `mask-composite`.

## Week 1 — Accounts (FR-1)
- Covered weekly: sign up → verify → sign in → sign out; unverified user can't sign in.
- Lockout after 5 wrong passwords; unlocks after 15 min; reset password clears the lockout.
- Rate limit returns 429 after 10 auth calls/min per IP; other endpoints unaffected.
- Verify link: expired (24 h), reused, wrong user id, tampered token.
- Reset link: expires after 30 min; reused; works only for confirmed accounts; old password stops working.
- Sign-up with an existing email → 409 with the "Sign in instead?" link; mixed-case email treated as the same.
- If org creation fails, the new account is removed (no orphan user).
- `returnUrl` only accepts in-app paths (`//evil.com` and absolute URLs go to `/`).
- CSRF: POST without `X-Requested-With` → 400; cross-site form post can't sign out or change data.
- Cookie flags in cloud: Secure, HttpOnly, SameSite=Lax; data-protection keys persisted across instances.
- Screens at 390 px and in light: Sign in, Sign up, Verify, Forgot, Reset, Accept invite (only dark desktop and the verify flow were checked this week).

## Week 1 — Roles (FR-2)
- Covered weekly: invite → accept with role; Member can't change roles; Free plan blocks the 11th user (members + pending invites).
- Accept re-checks the limit (two invites accepted when one seat is left).
- Only an Owner grants or removes Owner; the last Owner can't be demoted.
- Reports-to: no self, no cycles (A→B→A), cleared with null.
- Invite expired (7 days) → 410; resend issues a new token and the old link stops working; cancel invite.
- Existing account accepts with their password; wrong password → 401 and counts toward lockout.
- Guest org role: no org permissions; sees only projects they're added to (smoke covers listing + 404).
- Removed member's cookie stops working on the next request (role read per request).
- `/api/permissions` matches `Permissions.cs` and what the UI hides.

## Week 1 — Projects (FR-3)
- Covered weekly: create from template with creator as PM; pending seat binds on join; duplicate and former keys rejected; cross-org 404; archived is read-only; delete-for-good waits 30 days.
- Key validation (length, characters, lowercase input upper-cased); concurrent creates with the same key → one 409.
- Private (Members) project hidden from non-member Members; Org-visible project read-only for them.
- Last Project Manager can't be removed or demoted.
- Workflow: reorder, insert in the middle, rename, WIP limits 1–999, duplicate names rejected, delete requires a move target, tickets actually move (outbox), stale ids rejected.
- Archive needs the exact key; restore by PM/Admin; delete for good: Owner only, after 30 days, removes tickets (outbox `ProjectDeleted`).
- Star/unstar ordering; Show archived filter; open-ticket counts only for visible projects.
- Screens: Projects list, Create project, Settings tabs at 390 px and light/dark (workflow, members and list were checked this week).

## Week 1 — Tickets (FR-4)
- Covered weekly: create + status change with activity; 20 concurrent creates get unique numbers.
- Developer can move only their own tickets; Tester likewise; Team Lead any; assign self vs any; unassign self.
- Assignee must be a project member; sub-task parent must be in the same project and not a sub-task.
- Bug fields saved only on Bugs; severity values.
- Description HTML: `<script>`, `onerror`, `javascript:` links are stripped on display and in the editor.
- Old project key resolves `/tickets/OLD-1` and redirects to the current key.
- Archived project: ticket panel read-only; PATCH → 403 "archived".
- Activity: replayed outbox message doesn't duplicate entries; changes list labels/points/due date correctly.
- Side panel: Escape closes, focus returns, "Open full page" keeps context; mobile `/tickets/new` and full page at 390 px.

## Week 2 — Board and List (FR-5)
- Covered weekly: move changes status and order (API); Viewer can't move (API + Smoke); board moves optimistically, a refused move snaps back, Viewer has no move controls (spec).
- Developer/Tester can drag only their own tickets; Team Lead/PM any; archived project → no drag, PATCH 403.
- Reorder inside one column (rank between neighbours), drop on an empty column, drop at top/bottom; many reorders keep a stable order (float precision after ~50 halvings → renumber later).
- WIP count counts every ticket (filters don't change it); over the limit shows red.
- Filters combine (assignee, unassigned, type, label, blocked only, search on key and title); filters don't change the WIP total.
- List: sort by every column both ways, `aria-sort` set; inline status change respects permissions; empty state.
- Mobile 390 px: column tabs scroll to the column, swipe snaps one column, Move to menu works, no drag on touch.
- Keyboard: Move to menu reachable from every card the user can move; title opens the side panel.
- `/board` opens the last project, else the first, else the empty state.

## Week 2 — Comments, mentions, notifications (FR-6, FR-9, FR-10)
- Covered weekly: add/edit/delete own comment; can't edit/delete others'; Viewer reads but can't comment; mention → exactly one notification + one email, replay-safe; mention of a non-member dropped; org A gets 404 on org B comments (Smoke); mention parsing picks the longest name (spec).
- Comment on an archived project → 403; 5000-char limit; blank body rejected; 20 mentions max; self-mention gives nothing.
- Editing a comment never re-notifies; deleted comment shows "Comment deleted" and keeps its place.
- Assigned notification: on create with someone else as assignee and on reassign; none when you assign yourself.
- Notifications: filters All / Mentions / Assigned / Blockers / unread; mark one read; mark all read; another user's id on `/read` changes nothing; list capped at 100.
- Live: bell updates without reload (SignalR); reconnect after the API restarts; signed-out tab gets 401 on the hub; two tabs both update; several API replicas (cloud) deliver duplicates harmlessly.
- Email: subject/body text, link opens the ticket, no email to someone who left the org.
- Screens: ticket comments in panel + full page, Notifications desktop + 390 px, light + dark; @-suggestions with keyboard (↑/↓, Enter, Tab, Escape).

## Week 2 — My Day, blockers, QA, home routing (FR-7, FR-9.1)
- Covered weekly: blocked ticket shows in My Day and Pulse until unblocked (API); QA Fail needs a note and returns to In progress (API); My Day sections + empty state (spec).
- Block with a reason only; with a blocked-by key; unknown key → 400; blocking a ticket by itself → 400; changing only the blocked-by link logs nothing new; Blocked notification goes to the assignee, not the actor, once per block.
- QA: Pass moves to the first Done status; Fail without a note → 400; QA on a ticket not in Ready for QA → 409; Developer/Viewer → 403; projects with renamed QA columns.
- My Day: Due today and N d late use the browser's date (`today` param clamped to ±1 day of UTC); Done tickets never show; Ready for QA shows only for testers; other orgs' tickets never show (Smoke).
- Pulse: counts match the dashboard; refreshes on navigation and on a notification ping; hidden on phones.
- Home `/`: Owner/Admin or any project with `ticket.transition.any` → Dashboard; everyone else → My Day.
- Screens: My Day desktop + 390 px light + dark; ticket panel Blocked and QA sections.

## Week 2 — Super Dashboard, Appearance (FR-8, FR-18)
- Covered weekly: Project-scope counts for a seeded project; empty project shows zeros; another org's project → 404 (API); glass level → CSS vars, clamped, saved, Reset; reduced transparency → 0 (spec).
- Portfolio adds up only projects the user can open (private project of someone else not counted); My work counts only my tickets.
- Done this week: moved into a Done status in 7 days and still Done; reopened tickets drop out.
- Statuses with the same name add up across projects; custom names keep their category order.
- Workload: Unassigned row last; former members show "Former member".
- Live refresh on a notification ping; Project picker lists portfolio projects; no projects → empty message.
- Appearance: theme switch, presets highlight when both sliders match, sliders keyboard-operable, values survive reload (pre-paint script), disabled with reduced transparency.
- Screens: Dashboard + Profile desktop, 390 px, light + dark.

## Milestone 1 pass (Task 5, 19 Dec) — done
- Full suites: `dotnet test` 30 (all projects) and `ng test` 17 — pass. Must-for-beta added: lockout, auth rate limit 429, duplicate email any case, Developer moves only own tickets, CSRF header, cross-org My Day/Pulse/Dashboard, numbering per project, security headers + Secure cookie behind the proxy.
- E2E (Chromium + WebKit): sign up → verify → project → invite → ticket → Move to → @mention → live bell + Notifications page — pass twice in a row.
- axe WCAG 2.2 A/AA: Sign in + My Day, Board, Dashboard, Notifications, Profile × light/dark × 1280/390 px — 0 violations after fixes.
- Lighthouse (production build, gzip, local): Sign in mobile 97 / a11y 100 / BP 100, LCP 2.4 s; My Day, Board, Dashboard mobile 95, LCP 2.7 s (slow-4G simulation); desktop 100.
- Still open for the cloud: Lighthouse on the deployed SWA (HTTP/2, brotli, cache headers), service worker registration, cookie flags and headers on the real domain, data-protection keys surviving a restart, E2E in CI, manual device check (iPhone Safari, Android Chrome).

## Week 2 — Deploy prep (Task 6)
- Covered weekly: beta code required when set (none, wrong, right with case/spaces); signing keys stored in the DB; `/api/health/ready` 200; CSP hashes checked after build (CI).
- Cloud only (go-live check in `docs/LAUNCH-CHECKLIST.md`): stay signed in across an API restart; emailed link works after a restart; migrations on first start against an empty Azure DB; readiness probe fails when the DB firewall blocks the app; SWA linked backend keeps `/api` same-origin; headers on the real domain.

## Week 3 — Sprint settings, estimation, backlog, burndown (FR-3.7, FR-3.8, FR-5) — Milestone 2
- Covered weekly: Wed 6 Jan 2027 + 3 weeks → Tue 26 Jan 2027, 15 working days; same with holiday 26 Jan → 14 working days (`SprintCalendarTests`); sprint settings save/read back, no working days or pattern without `{n}` → 400; plan → start → burn down (committed, done, remaining, ideal ends at 0); complete with "ask" and unfinished tickets → 400, then to backlog; T-shirt scale keeps 13 and flags it off-scale (`SprintsTests`); Developer/Viewer read but can't edit settings or create sprints, org A gets 404 on org B's backlog/sprints (`SprintAccessTests`); backlog helpers (spec).
- Sprint dates: 2 weeks from Mon 4 Jan 2027 → End Sun 17 Jan 2027, 10 working days.
- Custom minimum: Fri 8 Jan 2027, 3 days → End Sun 10 Jan 2027.
- Custom limits: 2 or 43 days → rejected (3–42), in settings and in Edit sprint.
- Burndown ideal: 30 points over 10 working days → 3 per working day, flat on weekends and holidays.
- Carry-over: 2 unfinished tickets, rule "next sprint" → both in the next sprint (created if none planned); the completed sprint keeps its history and burndown.
- One active sprint: starting a second while one is active → 409 with "… is still active. Complete it before starting another sprint."
- Edit sprint: moving an end date shifts later planned sprints by the same days; a completed sprint can't be edited (409); renaming only changes nothing else.
- Backlog: drag rank persists; drag into a planned sprint; "Move to" menu on phones; Developer/Viewer see no drag handles and get 403 on `sprintId` PATCH; a ticket can't join a completed sprint or another project's sprint.
- Capacity: empty until the first completed sprint, then average done points of the last 3; over-capacity colour.
- Estimation: points only / hours only hide the other field; changing scale keeps values and flags off-scale ones.
- Board: defaults to the active sprint once sprints exist; "All tickets" and "Backlog" filters.
- Burndown: snapshot per ticket change (outbox) and on start; days before the first snapshot carry the first value; "today" is the UTC date; hover/focus tooltip and screen-reader table.
- Dashboard Project scope: Sprint progress card shows the active sprint, hidden when none.
- Screens: Backlog, Edit sprint, Complete sprint, Sprints and Estimation tabs, More page — desktop + 390 px, light + dark; keyboard drag alternative (Move to).

## Week 4 — Attachments and Project Drive (FR-4, FR-6, FR-17)
- Covered weekly: 20:00 UTC on 19 Dec 2026 is 20 Dec in Asia/Kolkata; unknown zone → UTC date (`ProjectTimeZoneTests`); 2 MiB image on PRJ-1 → in the ticket, in Assets, "Used in" = PRJ-1; org at 2047 of 2048 MB uploads 2 MB → 413, no SAS, nothing stored (`DriveTests`); org B asks for a read link / drive / delete on org A's file → 404; Viewer asks for an upload link or a folder → 403 (`Smoke.Security/FileAccessTests`); sizes, quota message, 25 MB kept / 25 MB + 1 refused in the browser (`drive.spec.ts`).
- Same file linked to 2 tickets, removed from 1 → stays, "Used in" = 1.
- Removed from both → moves to the trash at 0 links.
- 25 MB exactly (26214400 bytes) allowed; 25 MB + 1 byte (26214401) → 413 (server and client).
- Blocked types: .exe .bat .cmd .ps1 .sh .js .html .htm .svg .xml and the rest of `FileTypes.IsBlocked` → 400; case-insensitive (`.SVG`).
- 24 h unconfirmed cleanup: a pending upload older than 24 h is removed (blob + row); one 23 h old stays.
- 30-day trash purge: trashed 31 days ago with no links → removed; with a link → kept.
- Rename/move inside Assets refused (file into or out of Assets, folder rename/move of Assets) → 400.
- Dated-folder names in another time zone: project in Pacific/Auckland at 12:30 UTC → next day's date.
- Confirm with a blob of the wrong size → 400 and nothing kept; confirm with no blob → 409.
- Read link: images and PDFs inline, everything else `attachment`; content type from the server, not the client.
- Delete file used in tickets → 409 with the list; `?confirm=true` → unlinked and trashed; restore → back in its folder (Assets files go to the top level).
- Cancel mid-upload → no pending row left; network drop during PUT → pending row removed.
- Permissions: Developer renames/deletes own files only; PM any; Viewer/Guest download only; Team Lead can't delete others' files (week-4 DECISIONS #12).
- Folder delete only when empty; move a folder into its own child → 400.
- Storage bar and Drive "Storage" line match `/api/org/storage`; bar turns red at 90%.
- Paste image in ticket panel, full page and comment box; Camera on iPhone Safari and Android Chrome; drag-and-drop on desktop.
- Real Azure Storage: CORS rule created at start-up, SAS works from the deployed origin, CSP allows only the configured storage host (week-5 #4).
- Screens: Drive (list, grid, Assets by ticket/date, trash, details, delete warning), ticket attachments, Create ticket attachments, comment attachments, Admin storage bar — desktop + 390 px, light + dark.

## Week 5 — Health score, dashboard scopes, custom fields, time (FR-7.4, FR-8, FR-3.6, FR-3.7)
- Covered weekly: health main case (deductions 10+16+10+5 → 59 Off track) and edge case (caps 30+20+20+25 → 5) (`HealthScoreTests`); My team main case and no-reports edge (`DashboardScopesTests`); custom field values saved and invalid option → 400 (`CustomFieldsTests`, `custom-fields.spec.ts`); 90 min logged vs 8 h estimate, second timer → 409 (`TimeTrackingTests`, `time.spec.ts`); My reports only direct reports, org B can't read org A health, Team Lead deletes any file, CSP storage host (`Smoke.Security`).
- Perfect sprint (on the ideal line, no blockers, no reopens, no scope added) → 100 Healthy.
- No active sprint and fewer than 5 open tickets → "Not enough data yet".
- 0 verified tickets → reopen deduction 0.
- Slip exactly 10% → 0 points.
- Band edges: 80 Healthy / 79 At risk; 60 At risk / 59 Off track.
- Hours-only project uses hours for slip and scope.
- Health recomputes after a ticket change (outbox) and on the hourly pass; history keeps one row per day.
- Health line links open Backlog / Board with "Blocked only".
- My team includes indirect reports; tabs hidden without reports; Viewer can't see others' tickets in projects they aren't in.
- Burn-up with scope added mid-sprint; blockers-by-age bucket edges (1, 3, 7 days).
- Free plan 4th custom field → 402 with the upgrade message; Pro allows more.
- Required field missing on create → 400; field that doesn't apply to the ticket type is ignored.
- Each of the 7 field types: valid and invalid values; person field with a non-member → 400.
- Delete field asks first; restore within 30 days brings values back; after 30 days it's gone from the list.
- Board filter by select / checkbox / person field.
- Timer survives reload (checked once in the browser this week); stop after > 24 h → logs 24 h.
- Developer editing another person's time entry → 403; PM can.
- Duration parsing: "1h 30m", "90m", "1.5", "0", "abc", "25h".
- Timesheet week navigation and Monday start; entries from other orgs never shown.
- Screens: health card, dashboard tabs (My team, My reports), burn-up, blockers by age, Fields tab, ticket Fields section, Create ticket fields, board field filter, time log, Timesheet — desktop + 390 px, light + dark.
- Thumbnails (week-5 follow-up): covered weekly: 2000×1000 PNG → 480×240 WebP served for `?thumb=true`; a `.png` that isn't an image uploads and falls back to the original (`ThumbnailTests`). Deferred: JPEG with EXIF 6 comes out upright; 40 MP + 1 pixel skipped; animated GIF → first frame; two confirms at once (one resize at a time); delete / trash purge / project delete removes the `.thumb` blob; old files without a thumbnail fall back; real Azure blob read/write from the Linux container (checked against Azurite locally).
