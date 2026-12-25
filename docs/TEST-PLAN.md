# Test plan: deferred to milestone passes

During the week only the main case and one edge case per feature run (see CLAUDE.md Testing rules). Everything below runs at the milestone (29 Dec for v0.1).

**Milestone 2 pass (19 Dec 2026, branch `m2-test`):** every case below now ends with **Built** (and the test that covers it), **Done** (covered weekly or at Milestone 1) or **Dropped** (and why). Dropped cases that still deserve a test are repeated in the [Milestone 3](#milestone-3-later) list at the end. Nothing is left open.

## Week 1 · Task 1 Foundations

### Tenant filter and write guard (backend)
- Covered weekly: org A can't read org B's data; org A can't write into org B; no tenant sees nothing and can't write (`Smoke.Security`). **Done.** Now also every `/api` route walked for org B → 404 (`Smoke.Security/EndpointWalkTests`).
- Update or delete of an entity whose `OrgId` was changed in memory → blocked. **Built** (`PlatformBacklogTests`).
- Raw SQL / `FromSql` paths still apply the filter (or are reviewed by hand). **Built** (review): only two raw-SQL calls exist, `pg_notify` in `NotificationsDbContext` and the outbox claim in `Outbox.cs`; neither returns tenant rows.
- `IgnoreQueryFilters()` is never used outside admin/system code (grep check). **Built** (`PlatformBacklogTests`, allow-list of 3 files).
- Every new module's DbContext inherits `ModuleDbContext` (architecture test). **Built** (`PlatformBacklogTests`).
- The filter still applies with two modules and two schemas in one request. **Built** (`EndpointWalkTests`: Dashboard, My Day and Drive routes read several modules in one request and return nothing of org A).

### Outbox
- Covered weekly: the message commits with the change; a rollback leaves no message; the processor marks messages processed once. **Done.**
- Two workers at once never process the same message (`SKIP LOCKED`). **Built** (`PlatformBacklogTests`).
- The worker starts before the migrations ran: it logs an error and recovers on the next poll (seen manually 18 Dec). **Dropped**: needs a process started against an unmigrated DB; checked by hand 18 Dec and again by the cloud first start (`LAUNCH-CHECKLIST`).
- A large backlog drains in batches of 50 without holding long locks. **Built** (`PlatformBacklogTests`, batch size ≤ 50).
- Payload JSON round-trips for every event type. **Built** (`PlatformBacklogTests`).

### Frontend shell and tokens
- Pre-paint: no light flash when dark is saved; no flash when the OS is dark and nothing is saved. **Dropped**: a flash is visual timing, not testable in Vitest; owner device check.
- Glass at 0, 60 and 100 for cards and buttons: matches the canvas at the defaults; fully solid at 0. **Dropped**: visual compare against the canvas, owner check (CSS vars are covered by `glass.spec.ts`).
- `prefers-reduced-transparency` forces glass to 0 in both themes. **Done** (weekly spec).
- Theme toggle stays in sync across two open tabs (storage event: not built yet). **Dropped**: the feature isn't built; logged as "later" in week-1 DECISIONS.
- Keyboard: skip link, nav order, visible focus on every control, menu arrow keys, dialog focus trap and focus return, Escape closes overlays. **Dropped**: manual keyboard pass; axe covers focusable names and roles; overlays are Angular CDK (trap and return built in). Milestone 3.
- Screen reader: toasts are announced; icon buttons have labels; `aria-current` on the active nav item. **Built** for labels and roles (axe, `e2e/a11y.spec.ts`, 0 serious); announcements need a real screen reader → Milestone 3.
- 390 px: every placeholder route; tab bar safe-area inset on iOS; no horizontal scroll. **Dropped**: needs an iPhone; owner device check.
- PWA: installable, offline shell loads, a service worker update is picked up. **Dropped**: cloud only (service worker needs HTTPS on the real domain), `LAUNCH-CHECKLIST`.
- Performance: initial JS < 250 KB gzip (80 KB on 18 Dec); LCP < 2.5 s on 4G (Lighthouse). **Built** for the bundle (120 kB gzip on 19 Dec); Lighthouse → owner after deploy (see m2 REPORT).
- Cross-browser: Safari backdrop-filter, Firefox `color-mix` / `mask-composite`. **Built** for WebKit (E2E runs in WebKit); Firefox blocked until its Playwright build is installed (m2 REPORT).

## Week 1 — Accounts (FR-1)
- Covered weekly: sign up → verify → sign in → sign out; unverified user can't sign in. **Done.**
- Lockout after 5 wrong passwords; unlocks after 15 min; reset password clears the lockout. **Built** (Milestone 1 lockout test + `AccountsBacklogTests`).
- Rate limit returns 429 after 10 auth calls/min per IP; other endpoints unaffected. **Done** (Milestone 1).
- Verify link: expired (24 h), reused, wrong user id, tampered token. **Built** (`AccountsBacklogTests`; expiry asserted as the 24 h token lifespan because Identity's clock can't be shifted in the test host).
- Reset link: expires after 30 min; reused; works only for confirmed accounts; old password stops working. **Built** (`AccountsBacklogTests`, same note on expiry).
- Sign-up with an existing email → 409 with the "Sign in instead?" link; mixed-case email treated as the same. **Done** (Milestone 1).
- If org creation fails, the new account is removed (no orphan user). **Dropped**: needs fault injection into the Orgs module; the race version (invite accept over the limit leaves no orphan) is **Built** in `OrgsBacklogTests`. Milestone 3.
- `returnUrl` only accepts in-app paths (`//evil.com` and absolute URLs go to `/`). **Dropped** in this pass → Milestone 3 (sign-in spec case).
- CSRF: POST without `X-Requested-With` → 400; cross-site form post can't sign out or change data. **Done** (Milestone 1 `State_change_without_the_csrf_header_is_rejected`; a cross-site form can't set that header).
- Cookie flags in cloud: Secure, HttpOnly, SameSite=Lax; data-protection keys persisted across instances. **Dropped**: cloud only, `LAUNCH-CHECKLIST` (Secure behind the proxy is **Done**, Milestone 1).
- Screens at 390 px and in light: Sign in, Sign up, Verify, Forgot, Reset, Accept invite (only dark desktop and the verify flow were checked this week). **Built** for Sign in (axe); others → Milestone 3 visual pass.

## Week 1 — Roles (FR-2)
- Covered weekly: invite → accept with role; Member can't change roles; Free plan blocks the 11th user (members + pending invites). **Done.**
- Accept re-checks the limit (two invites accepted when one seat is left). **Built** (`OrgsBacklogTests`).
- Only an Owner grants or removes Owner; the last Owner can't be demoted. **Built** (`OrgsBacklogTests`).
- Reports-to: no self, no cycles (A→B→A), cleared with null. **Built** (`OrgsBacklogTests`).
- Invite expired (7 days) → 410; resend issues a new token and the old link stops working; cancel invite. **Built** (`OrgsBacklogTests`).
- Existing account accepts with their password; wrong password → 401 and counts toward lockout. **Built** (`OrgsBacklogTests`).
- Guest org role: no org permissions; sees only projects they're added to (smoke covers listing + 404). **Done** (Smoke).
- Removed member's cookie stops working on the next request (role read per request). **Dropped** in this pass → Milestone 3.
- `/api/permissions` matches `Permissions.cs` and what the UI hides. **Built** for the API (`OrgsBacklogTests`); the UI side is covered by the Viewer/Developer route walk (`EndpointWalkTests`).

## Week 1 — Projects (FR-3)
- Covered weekly: create from template with creator as PM; pending seat binds on join; duplicate and former keys rejected; cross-org 404; archived is read-only; delete-for-good waits 30 days. **Done.**
- Key validation (length, characters, lowercase input upper-cased); concurrent creates with the same key → one 409. **Built** (`TicketRulesBacklogTests`).
- Private (Members) project hidden from non-member Members; Org-visible project read-only for them. **Built** (`TicketRulesBacklogTests` for hidden; read-only is the Viewer walk in `EndpointWalkTests`).
- Last Project Manager can't be removed or demoted. **Built** (`TicketRulesBacklogTests`).
- Workflow: reorder, insert in the middle, rename, WIP limits 1–999, duplicate names rejected, delete requires a move target, tickets actually move (outbox), stale ids rejected. **Built** for WIP and duplicate names (`TicketRulesBacklogTests`); reorder/insert/delete-with-move → Milestone 3.
- Archive needs the exact key; restore by PM/Admin; delete for good: Owner only, after 30 days, removes tickets (outbox `ProjectDeleted`). **Built** (`ProjectDeleteCascadeTests`: every row and blob gone; found and fixed custom fields left behind). Exact-key and restore → Milestone 3.
- Star/unstar ordering; Show archived filter; open-ticket counts only for visible projects. **Dropped** in this pass → Milestone 3 (portfolio visibility is **Built** in `DashboardBacklogTests`).
- Screens: Projects list, Create project, Settings tabs at 390 px and light/dark (workflow, members and list were checked this week). **Built** for Sprints, Estimation and Fields tabs (axe); others → Milestone 3 visual pass.

## Week 1 — Tickets (FR-4)
- Covered weekly: create + status change with activity; 20 concurrent creates get unique numbers. **Done.**
- Developer can move only their own tickets; Tester likewise; Team Lead any; assign self vs any; unassign self. **Built** (Milestone 1 + `TicketRulesBacklogTests` for assignment; route-level role walk in `EndpointWalkTests`).
- Assignee must be a project member; sub-task parent must be in the same project and not a sub-task. **Built** (`TicketRulesBacklogTests`).
- Bug fields saved only on Bugs; severity values. **Built** (`TicketRulesBacklogTests`).
- Description HTML: `<script>`, `onerror`, `javascript:` links are stripped on display and in the editor. **Built** (`rich-text.spec.ts`).
- Old project key resolves `/tickets/OLD-1` and redirects to the current key. **Built** (`TicketRulesBacklogTests`).
- Archived project: ticket panel read-only; PATCH → 403 "archived". **Done** (`Archived_project_is_read_only`).
- Activity: replayed outbox message doesn't duplicate entries; changes list labels/points/due date correctly. **Dropped** in this pass → Milestone 3.
- Side panel: Escape closes, focus returns, "Open full page" keeps context; mobile `/tickets/new` and full page at 390 px. **Dropped**: manual keyboard/visual pass → Milestone 3.

## Week 2 — Board and List (FR-5)
- Covered weekly: move changes status and order (API); Viewer can't move (API + Smoke); board moves optimistically, a refused move snaps back, Viewer has no move controls (spec). **Done.**
- Developer/Tester can drag only their own tickets; Team Lead/PM any; archived project → no drag, PATCH 403. **Done** (Milestone 1 + `Archived_project_is_read_only`).
- Reorder inside one column (rank between neighbours), drop on an empty column, drop at top/bottom; many reorders keep a stable order (float precision after ~50 halvings → renumber later). **Dropped** in this pass → Milestone 3.
- WIP count counts every ticket (filters don't change it); over the limit shows red. **Dropped** in this pass → Milestone 3.
- Filters combine (assignee, unassigned, type, label, blocked only, search on key and title); filters don't change the WIP total. **Built** for the custom-field filter (E2E `m2-flows`); combinations → Milestone 3.
- List: sort by every column both ways, `aria-sort` set; inline status change respects permissions; empty state. **Dropped** in this pass → Milestone 3.
- Mobile 390 px: column tabs scroll to the column, swipe snaps one column, Move to menu works, no drag on touch. **Dropped**: touch needs a device; owner check.
- Keyboard: Move to menu reachable from every card the user can move; title opens the side panel. **Done** (E2E beta flow uses Move to).
- Board phone chips scroll to their column, and `/app/projects/:id` with no query opens as Board without swimlanes. **Done** (`board.spec.ts`; checked in Chromium at 390 px on 24 Dec 2026, with and without lanes). Safari and a real phone → Milestone 3.
- `/board` opens the last project, else the first, else the empty state. **Dropped** in this pass → Milestone 3.

## Week 2 — Comments, mentions, notifications (FR-6, FR-9, FR-10)
- Covered weekly: add/edit/delete own comment; can't edit/delete others'; Viewer reads but can't comment; mention → exactly one notification + one email, replay-safe; mention of a non-member dropped; org A gets 404 on org B comments (Smoke); mention parsing picks the longest name (spec). **Done.**
- Comment on an archived project → 403; 5000-char limit; blank body rejected; 20 mentions max; self-mention gives nothing. **Built** for archived, 5000 and blank (`TicketRulesBacklogTests`); 20 max and self → Milestone 3.
- Editing a comment never re-notifies; deleted comment shows "Comment deleted" and keeps its place. **Built** for no re-notify (`TicketRulesBacklogTests`); deleted placeholder → Milestone 3.
- Assigned notification: on create with someone else as assignee and on reassign; none when you assign yourself. **Dropped** in this pass → Milestone 3.
- Notifications: filters All / Mentions / Assigned / Blockers / unread; mark one read; mark all read; another user's id on `/read` changes nothing; list capped at 100. **Built** for another user's id (`TicketRulesBacklogTests`); filters and cap → Milestone 3.
- Live: bell updates without reload (SignalR); reconnect after the API restarts; signed-out tab gets 401 on the hub; two tabs both update; several API replicas (cloud) deliver duplicates harmlessly. **Built** for live bell (E2E beta flow; fixed the dev proxy so WebSockets pass); reconnect, two tabs and replicas → cloud/owner.
- Email: subject/body text, link opens the ticket, no email to someone who left the org. **Done** for the link (E2E reads the mail drop); left-org → Milestone 3.
- Screens: ticket comments in panel + full page, Notifications desktop + 390 px, light + dark; @-suggestions with keyboard (↑/↓, Enter, Tab, Escape). **Done** for Notifications (Milestone 1 axe); @-suggestion keyboard → Milestone 3.

## Week 2 — My Day, blockers, QA, home routing (FR-7, FR-9.1)
- Covered weekly: blocked ticket shows in My Day and Pulse until unblocked (API); QA Fail needs a note and returns to In progress (API); My Day sections + empty state (spec). **Done.**
- Block with a reason only; with a blocked-by key; unknown key → 400; blocking a ticket by itself → 400; changing only the blocked-by link logs nothing new; Blocked notification goes to the assignee, not the actor, once per block. **Built** for unknown key and self (`TicketRulesBacklogTests`) and block with a reason (E2E health flow); notification target → Milestone 3.
- QA: Pass moves to the first Done status; Fail without a note → 400; QA on a ticket not in Ready for QA → 409; Developer/Viewer → 403; projects with renamed QA columns. **Built** (`TicketRulesBacklogTests`), renamed columns → Milestone 3.
- My Day: Due today and N d late use the browser's date (`today` param clamped to ±1 day of UTC); Done tickets never show; Ready for QA shows only for testers; other orgs' tickets never show (Smoke). **Built** for the clamp (`DashboardBacklogTests`); rest **Done** (weekly + Smoke).
- Pulse: counts match the dashboard; refreshes on navigation and on a notification ping; hidden on phones. **Dropped** in this pass → Milestone 3.
- Home `/`: Owner/Admin or any project with `ticket.transition.any` → Dashboard; everyone else → My Day. **Dropped** in this pass → Milestone 3.
- Screens: My Day desktop + 390 px light + dark; ticket panel Blocked and QA sections. **Done** (Milestone 1 axe for My Day); ticket panel sections via `/tickets/KEY` in the M2 axe run.

## Week 2 — Super Dashboard, Appearance (FR-8, FR-18)
- Covered weekly: Project-scope counts for a seeded project; empty project shows zeros; another org's project → 404 (API); glass level → CSS vars, clamped, saved, Reset; reduced transparency → 0 (spec). **Done.**
- Portfolio adds up only projects the user can open (private project of someone else not counted); My work counts only my tickets. **Built** (`DashboardBacklogTests`).
- Done this week: moved into a Done status in 7 days and still Done; reopened tickets drop out. **Dropped** in this pass → Milestone 3.
- Statuses with the same name add up across projects; custom names keep their category order. **Dropped** in this pass → Milestone 3.
- Workload: Unassigned row last; former members show "Former member". **Dropped** in this pass → Milestone 3.
- Live refresh on a notification ping; Project picker lists portfolio projects; no projects → empty message. **Dropped** in this pass → Milestone 3.
- Appearance: theme switch, presets highlight when both sliders match, sliders keyboard-operable, values survive reload (pre-paint script), disabled with reduced transparency. **Done** for the values (weekly spec); the rest is a manual check → Milestone 3.
- Screens: Dashboard + Profile desktop, 390 px, light + dark. **Done** (Milestone 1 axe) and the Project / My team / My reports tabs in the M2 axe run.

## Milestone 1 pass (Task 5, 19 Dec) — done
- Full suites: `dotnet test` 30 (all projects) and `ng test` 17 — pass. Must-for-beta added: lockout, auth rate limit 429, duplicate email any case, Developer moves only own tickets, CSRF header, cross-org My Day/Pulse/Dashboard, numbering per project, security headers + Secure cookie behind the proxy.
- E2E (Chromium + WebKit): sign up → verify → project → invite → ticket → Move to → @mention → live bell + Notifications page — pass twice in a row.
- axe WCAG 2.2 A/AA: Sign in + My Day, Board, Dashboard, Notifications, Profile × light/dark × 1280/390 px — 0 violations after fixes.
- Lighthouse (production build, gzip, local): Sign in mobile 97 / a11y 100 / BP 100, LCP 2.4 s; My Day, Board, Dashboard mobile 95, LCP 2.7 s (slow-4G simulation); desktop 100.
- Still open for the cloud: Lighthouse on the deployed SWA (HTTP/2, brotli, cache headers), service worker registration, cookie flags and headers on the real domain, data-protection keys surviving a restart, E2E in CI, manual device check (iPhone Safari, Android Chrome).

## Week 2 — Deploy prep (Task 6)
- Covered weekly: beta code required when set (none, wrong, right with case/spaces); signing keys stored in the DB; `/api/health/ready` 200; CSP hashes checked after build (CI). **Done.**
- Cloud only (go-live check in `docs/LAUNCH-CHECKLIST.md`): stay signed in across an API restart; emailed link works after a restart; migrations on first start against an empty Azure DB; readiness probe fails when the DB firewall blocks the app; SWA linked backend keeps `/api` same-origin; headers on the real domain. **Dropped** here: cloud only, stays in `LAUNCH-CHECKLIST`.

## Week 3 — Sprint settings, estimation, backlog, burndown (FR-3.7, FR-3.8, FR-5) — Milestone 2
- Covered weekly: Wed 6 Jan 2027 + 3 weeks → Tue 26 Jan 2027, 15 working days; same with holiday 26 Jan → 14 working days (`SprintCalendarTests`); sprint settings save/read back, no working days or pattern without `{n}` → 400; plan → start → burn down (committed, done, remaining, ideal ends at 0); complete with "ask" and unfinished tickets → 400, then to backlog; T-shirt scale keeps 13 and flags it off-scale (`SprintsTests`); Developer/Viewer read but can't edit settings or create sprints, org A gets 404 on org B's backlog/sprints (`SprintAccessTests`); backlog helpers (spec). **Done.**
- Sprint dates: 2 weeks from Mon 4 Jan 2027 → End Sun 17 Jan 2027, 10 working days. **Built** (`SprintRulesBacklogTests`).
- Custom minimum: Fri 8 Jan 2027, 3 days → End Sun 10 Jan 2027. **Built** (`SprintRulesBacklogTests`).
- Custom limits: 2 or 43 days → rejected (3–42), in settings and in Edit sprint. **Built** (`SprintRulesBacklogTests`, settings, create and edit).
- Burndown ideal: 30 points over 10 working days → 3 per working day, flat on weekends and holidays. **Built** (`SprintRulesBacklogTests`).
- Carry-over: 2 unfinished tickets, rule "next sprint" → both in the next sprint (created if none planned); the completed sprint keeps its history and burndown. **Built** (`SprintRulesBacklogTests`; E2E `m2-flows` sprint flow too).
- One active sprint: starting a second while one is active → 409 with "… is still active. Complete it before starting another sprint." **Built** (`SprintRulesBacklogTests`).
- Edit sprint: moving an end date shifts later planned sprints by the same days; a completed sprint can't be edited (409); renaming only changes nothing else. **Built** (`SprintRulesBacklogTests`).
- Backlog: drag rank persists; drag into a planned sprint; "Move to" menu on phones; Developer/Viewer see no drag handles and get 403 on `sprintId` PATCH; a ticket can't join a completed sprint or another project's sprint. **Built** for the API rules (`SprintRulesBacklogTests`), Move to (E2E) and each row finding its drop list (`backlog.spec.ts`); a mouse drag was checked once in Chromium with a throwaway script on 24 Dec 2026, its E2E is still open; drag rank → Milestone 3.
- Capacity: empty until the first completed sprint, then average done points of the last 3; over-capacity colour. **Built** for the first completed sprint (`SprintRulesBacklogTests`); 3-sprint average → Milestone 3.
- Estimation: points only / hours only hide the other field; changing scale keeps values and flags off-scale ones. **Done** (scale, weekly) and hours-only scoring **Built** (`SprintRulesBacklogTests`); hidden field is a UI check → Milestone 3.
- Board: defaults to the active sprint once sprints exist; "All tickets" and "Backlog" filters. **Built** (E2E `m2-flows`: board after start shows the sprint tickets).
- Burndown: snapshot per ticket change (outbox) and on start; days before the first snapshot carry the first value; "today" is the UTC date; hover/focus tooltip and screen-reader table. **Done** (weekly burn-down test; burndown chart in E2E); tooltip/day points now named for screen readers (axe fix). Snapshot timing → Milestone 3.
- Dashboard Project scope: Sprint progress card shows the active sprint, hidden when none. **Dropped** in this pass → Milestone 3.
- Screens: Backlog, Edit sprint, Complete sprint, Sprints and Estimation tabs, More page — desktop + 390 px, light + dark; keyboard drag alternative (Move to). **Built** (axe on Backlog, Edit sprint, Sprints, Estimation tabs × light/dark × 1280/390; Move to in E2E). Complete sprint dialog and More page → Milestone 3.

## Week 4 — Attachments and Project Drive (FR-4, FR-6, FR-17)
- Covered weekly: 20:00 UTC on 19 Dec 2026 is 20 Dec in Asia/Kolkata; unknown zone → UTC date (`ProjectTimeZoneTests`); 2 MiB image on PRJ-1 → in the ticket, in Assets, "Used in" = PRJ-1; org at 2047 of 2048 MB uploads 2 MB → 413, no SAS, nothing stored (`DriveTests`); org B asks for a read link / drive / delete on org A's file → 404; Viewer asks for an upload link or a folder → 403 (`Smoke.Security/FileAccessTests`); sizes, quota message, 25 MB kept / 25 MB + 1 refused in the browser (`drive.spec.ts`). **Done.**
- Same file linked to 2 tickets, removed from 1 → stays, "Used in" = 1. **Built** (`DriveBacklogTests`; E2E files flow).
- Removed from both → moves to the trash at 0 links. **Built** (`DriveBacklogTests`).
- 25 MB exactly (26214400 bytes) allowed; 25 MB + 1 byte (26214401) → 413 (server and client). **Built** (`DriveBacklogTests`; client was weekly).
- Blocked types: .exe .bat .cmd .ps1 .sh .js .html .htm .svg .xml and the rest of `FileTypes.IsBlocked` → 400; case-insensitive (`.SVG`). **Built** (`DriveBacklogTests`).
- 24 h unconfirmed cleanup: a pending upload older than 24 h is removed (blob + row); one 23 h old stays. **Built** (`DriveBacklogTests`).
- 30-day trash purge: trashed 31 days ago with no links → removed; with a link → kept. **Built** (`DriveBacklogTests`, also 29 days kept).
- Rename/move inside Assets refused (file into or out of Assets, folder rename/move of Assets) → 400. **Built** (`DriveBacklogTests`).
- Dated-folder names in another time zone: project in Pacific/Auckland at 12:30 UTC → next day's date. **Done** by the same date rule as the weekly Asia/Kolkata case (`ProjectTimeZoneTests`); a second zone adds no new path.
- Confirm with a blob of the wrong size → 400 and nothing kept; confirm with no blob → 409. **Built** (`DriveBacklogTests`).
- Read link: images and PDFs inline, everything else `attachment`; content type from the server, not the client. **Built** (`DriveBacklogTests`).
- Delete file used in tickets → 409 with the list; `?confirm=true` → unlinked and trashed; restore → back in its folder (Assets files go to the top level). **Built** (`DriveBacklogTests`; E2E asks first).
- Cancel mid-upload → no pending row left; network drop during PUT → pending row removed. **Built** for cancel (`DriveBacklogTests`); a dropped PUT leaves a pending row that the 24 h cleanup removes (**Built** above).
- Permissions: Developer renames/deletes own files only; PM any; Viewer/Guest download only; Team Lead can't delete others' files (week-4 DECISIONS #12). **Built** (`DriveBacklogTests`, Viewer in `EndpointWalkTests`). Team Lead was changed to "deletes any" in week 5 (Smoke, weekly).
- Folder delete only when empty; move a folder into its own child → 400. **Built** (`DriveBacklogTests`).
- Storage bar and Drive "Storage" line match `/api/org/storage`; bar turns red at 90%. **Built** for the numbers (`DriveBacklogTests`); red bar is visual → Milestone 3.
- Paste image in ticket panel, full page and comment box; Camera on iPhone Safari and Android Chrome; drag-and-drop on desktop. **Dropped**: clipboard and camera need a real device; owner check.
- Real Azure Storage: CORS rule created at start-up, SAS works from the deployed origin, CSP allows only the configured storage host (week-5 #4). **Dropped** here: cloud only, `LAUNCH-CHECKLIST` (works against Azurite in E2E).
- Screens: Drive (list, grid, Assets by ticket/date, trash, details, delete warning), ticket attachments, Create ticket attachments, comment attachments, Admin storage bar — desktop + 390 px, light + dark. **Built** for Drive and ticket attachments (axe × light/dark × 1280/390); grid, trash, details and Admin bar → Milestone 3 visual pass.

## Week 5 — Health score, dashboard scopes, custom fields, time (FR-7.4, FR-8, FR-3.6, FR-3.7)
- Covered weekly: health main case (deductions 10+16+10+5 → 59 Off track) and edge case (caps 30+20+20+25 → 5) (`HealthScoreTests`); My team main case and no-reports edge (`DashboardScopesTests`); custom field values saved and invalid option → 400 (`CustomFieldsTests`, `custom-fields.spec.ts`); 90 min logged vs 8 h estimate, second timer → 409 (`TimeTrackingTests`, `time.spec.ts`); My reports only direct reports, org B can't read org A health, Team Lead deletes any file, CSP storage host (`Smoke.Security`). **Done.**
- Perfect sprint (on the ideal line, no blockers, no reopens, no scope added) → 100 Healthy. **Built** (`SprintRulesBacklogTests`).
- No active sprint and fewer than 5 open tickets → "Not enough data yet". **Built** (`SprintRulesBacklogTests`).
- 0 verified tickets → reopen deduction 0. **Built** (`SprintRulesBacklogTests`).
- Slip exactly 10% → 0 points. **Built** (`SprintRulesBacklogTests`, also 11% → 1).
- Band edges: 80 Healthy / 79 At risk; 60 At risk / 59 Off track. **Built** (`SprintRulesBacklogTests`).
- Hours-only project uses hours for slip and scope. **Built** (`SprintRulesBacklogTests`).
- Health recomputes after a ticket change (outbox) and on the hourly pass; history keeps one row per day. **Built** for history (`DashboardBacklogTests`) and the recompute after a block (E2E health flow).
- Health line links open Backlog / Board with "Blocked only". **Dropped** in this pass → Milestone 3.
- My team includes indirect reports; tabs hidden without reports; Viewer can't see others' tickets in projects they aren't in. **Done** (weekly `DashboardScopesTests` main case counts indirect reports; no-reports edge).
- Burn-up with scope added mid-sprint; blockers-by-age bucket edges (1, 3, 7 days). **Built** for buckets (`DashboardBacklogTests`); burn-up scope → Milestone 3.
- Free plan 4th custom field → 402 with the upgrade message; Pro allows more. **Built** (`CustomFieldsBacklogTests`).
- Required field missing on create → 400; field that doesn't apply to the ticket type is ignored. **Built** (`CustomFieldsBacklogTests`). Note: a required field that doesn't apply is not demanded; a value *sent* for one is refused with 400 (m2 DECISIONS #6).
- Each of the 7 field types: valid and invalid values; person field with a non-member → 400. **Built** (`CustomFieldsBacklogTests`).
- Delete field asks first; restore within 30 days brings values back; after 30 days it's gone from the list. **Built** (`CustomFieldsBacklogTests`).
- Board filter by select / checkbox / person field. **Built** for select (E2E custom-field flow); checkbox/person → Milestone 3.
- Timer survives reload (checked once in the browser this week); stop after > 24 h → logs 24 h. **Built** (E2E time flow; `TimeBacklogTests`).
- Developer editing another person's time entry → 403; PM can. **Built** (`TimeBacklogTests`).
- Duration parsing: "1h 30m", "90m", "1.5", "0", "abc", "25h". **Built** (`time.spec.ts`; server refuses > 24 h in `TimeBacklogTests`).
- Timesheet week navigation and Monday start; entries from other orgs never shown. **Built** (`TimeBacklogTests`; org scoping in `EndpointWalkTests`).
- Screens: health card, dashboard tabs (My team, My reports), burn-up, blockers by age, Fields tab, ticket Fields section, Create ticket fields, board field filter, time log, Timesheet — desktop + 390 px, light + dark. **Built** (axe × light/dark × 1280/390 on health card, My team, My reports, Fields tab, ticket page, Timesheet: 0 serious after fixes). Create ticket dialog → Milestone 3.
- Thumbnails (week-5 follow-up): covered weekly: 2000×1000 PNG → 480×240 WebP served for `?thumb=true`; a `.png` that isn't an image uploads and falls back to the original (`ThumbnailTests`). Deferred: JPEG with EXIF 6 comes out upright (**Built**, `ThumbnailBacklogTests`); 40 MP + 1 pixel skipped (**Built**); animated GIF → first frame (**Dropped**: no GIF encoder in the test project to build a fixture; SkiaSharp decodes frame 0 by default); two confirms at once (**Built**, and two real 40 MP PNGs at once peaked at 375 MB in the local API, see m2 REPORT); delete / trash purge / project delete removes the `.thumb` blob (**Built**, `DriveBacklogTests`, `ProjectDeleteCascadeTests`); old files without a thumbnail fall back (**Done**, weekly fallback test); real Azure blob read/write from the Linux container (**Dropped** here: cloud only, `LAUNCH-CHECKLIST`).

## Milestone 3 (later)
Cases dropped above that still deserve a test, lowest risk first left out. None blocks the beta.
- Workflow reorder / insert / delete-with-move-target; archive needs the exact key; restore by PM/Admin.
- Star ordering, Show archived filter, `/board` landing rules, home `/` routing, `returnUrl` only in-app.
- Removed member's cookie stops working on the next request; org-creation failure leaves no orphan (fault injection).
- Board: rank reorder and renumbering, WIP count with filters, filter combinations, List sort and `aria-sort`.
- Notifications: filters, mark all read, cap 100, assigned notification rules, no email after leaving; 20 mentions max, self-mention, deleted comment placeholder; Blocked notification target.
- Dashboard: Done this week, same-name statuses, Workload order, Sprint progress card, live refresh, burn-up with scope added, health line links.
- Activity replay duplicates; burndown snapshot timing; capacity 3-sprint average; QA with renamed columns; board filter by checkbox/person.
- Visual + keyboard pass on screens axe can't judge: account screens at 390/light, Create project, Complete sprint, Create ticket, Drive grid/trash/details, Admin storage bar, More page; Escape/focus return; screen-reader announcements.
- Firefox E2E (needs `npx playwright install firefox`).

## Week 7: landing site, pricing, legal (launch phase)
Weekly tests built: `seo-files.spec.ts` (every page has title/description, missing description fails `check:pages`), `consent.spec.ts` (no GA before Accept, GA after), `MarketingRoutesTests` (301s, noindex, no traversal), `PersonalDataTests` (export only my data, sole Owner can't delete), `MarketingFormsTests` (duplicate waitlist email = one row + one email, honeypot dropped, contact saved + emailed, terms version stored). Deferred to the launch test pass:
- SEO: Google Rich Results test on Home (Organization, SoftwareApplication offers) and Pricing (FAQPage); every OG card checked in a share preview (LinkedIn, Slack, X); canonical points at the real domain once it exists; `noindex` and `Disallow: /` removed when `INDEXABLE` turns true.
- Lighthouse mobile on every marketing page: LCP < 2.0 s, CLS < 0.05, Perf ≥ 90, SEO 100. Hero image has width/height and is WebP.
- axe WCAG 2.2 AA on all 18 marketing pages, light + dark, 1280 + 390 px; keyboard: skip link, consent banner focus order, legal table of contents.
- Cross-browser (Chromium, WebKit, Firefox) and real devices for the header, pricing table scroll and consent banner.
- Broken links: every internal link and every legal cross-link (crawler over the built `dist`).
- Consent: choice kept 182 days then asked again; "Cookie settings" reopens the banner; Reject → no `_ga` cookie and no request to Google; EU/UK visit with a VPN.
- GA4 events fire once each: `join_beta_submit`, `signup_start`, `pricing_view`, `contact_submit`; nothing fires under `/app`.
- Waitlist: confirm link used twice; expired/unknown token; rate limit (6th request in a minute → 429); invalid team size / role → 400.
- Contact: rate limit; owner email missing → saved + warning logged; long message limit.
- Redirects in the deployed Static Web Apps + Container Apps setup (not only the API host): `/board/123?x=1` → 301 `/app/board/123?x=1`; old email links from weeks 1–6.
- Terms: sign-up without the box → 400; invite accept for a new account without the box → 400; existing user accepting an invite isn't asked.
- Your data: export includes every module's section; delete with a wrong password → 400; after delete the old cookie no longer works, sign-in fails, comments show "Deleted user"; Owner who transferred ownership can delete.
- Admin inbox: operator sees waitlist + contact; normal Admin/Owner gets 404.
- Legal: a lawyer reviews all six pages; every [PLACEHOLDER] filled; subprocessor list matches the real cloud setup; version + change log bump on each edit.
- Service worker: registers only under `/app`; marketing pages never served from the SW cache.

## Week 8: tickets, milestones, My Day (Milestone 3)
Weekly tests built: `TicketCompletenessTests` (hierarchy main, move edge with old key and status map, links + duplicate close, checklist + history, watchers, clone), `MilestonesTests` (progress main, missed edge), `MyDayPlanTests` (ranking main, bucket reset edge, reviews + mentions), `Week8AccessTests` in Smoke.Security (bulk edit skips tickets without permission; private to-dos invisible to manager, admin, owner), `EndpointWalkTests` covers every new route; specs `my-day.spec.ts`, `milestones.spec.ts`. Deferred:
- Reverse links: every type shows its reverse on the other ticket; removing from either side removes both; link across projects the user can't see is refused.
- Clone options: with/without sub-tasks × with/without attachments; clone of a sub-task / epic; "Copy of" title at 300 chars.
- Milestone missed status: target date passes in the user's time zone (not UTC); Released/Done never show Missed; deleting a milestone clears tickets.
- Bucket reset across a time-zone week boundary (Sunday 23:30 in UTC+5:30 vs UTC); pins survive the reset.
- Bulk edit of 200 tickets (time, one activity entry each, 201 → 400); mixed projects with different statuses.
- Move: epic with children, ticket with time entries, timers and comments; attachments stay in the old project's Drive (known gap); custom field values dropped.
- My Day: drag between buckets and pinned reorder with mouse and keyboard; swipe actions on real iOS/Android; Review "Reviewed" clears only the reviewer flag; QA opens the ticket.
- Visual + keyboard pass: ticket panel (watch, more menu, clone/move sections, checklist drag, links), Epic children, milestones list/detail, bulk bar, My Day buckets, light/dark, 390 px.

## Week 9: QA, notifications, escalation, standup (Milestone 3)
Weekly tests built: `Week9QaEscalationTests` (escalation main Fri 15 Jan 10:00 + N=2 → L1 Tue 19 Jan 10:00, L2 Thu 21 Jan 10:00; edge holiday Mon 18 → L1 Wed 20 10:00; pass rate main 15/3/1/1 → 78.9% Not ready; case version kept in old runs; failed → bug prefilled and linked; escalation job notifies lead then PM and Pulse counts it; unblock resets), `Week9NotificationsTests` (digest edge Asia/Kolkata: one per day after 08:00 IST, none without events; replay dedupe; 6 events fold into one; unsubscribe link, forged token, invalid prefs), `QaStatesUpgradeTests`, `Week9AccessTests` in Smoke.Security (Developer can view but not edit test cases; Viewer can't create runs; org B gets 404 on org A's runs; private to-dos absent from standup draft and team page), `EndpointWalkTests` covers every new route; specs `qa.spec.ts`, `notifications.spec.ts`, `standup.spec.ts`. Deferred:
- Case versioning in old runs: edit a case three times between runs; each run shows its own version; archived case still shows in old runs.
- Failed → bug prefill: every field (title, steps, expected, actual, environment, severity from priority, label, milestone, story links); second "Create bug" → 409; bug from a case with no stories.
- QA state migration on custom workflows: project without "Ready for QA" untouched; project that already has In QA/Verified/Reopened untouched; positions renumbered; tickets keep their status.
- Unsubscribe token expiry (60 days), token for another org/user, digest vs per-kind link, link used twice.
- Batching window edges: 5 vs 6 events, events 9:59 vs 10:01 apart, read notifications not counted.
- Due soon / overdue across DST (America/New_York, Europe/London) and for users without a time zone.
- Unblock / re-block resets the escalation clock; holidays added after blocking; N changed while blocked.
- Standup with no activity (empty draft), posting twice in a day replaces, past-day page read-only, lead digest content.
- Readiness thresholds at exactly 80% and 95%; open Critical with 100% pass rate; no run → Not ready.
- Viewer can't create runs or record results (UI hides the buttons, server 403).
- Two workers running the hourly jobs at once (digest sent once?).
- Visual + keyboard pass: test cases list/editor, test run (desktop + 390), readiness, notification grid, unsubscribe page, standup page and dialog, escalated chip/badge/Pulse pill, light/dark.
- Flaky pre-existing tests: `SprintsTests.Plan_start_and_burn_down_a_sprint` and `TimeBacklogTests.Durations_of_1_minute…` fail between 18:30 and 24:00 UTC (UTC date vs Asia/Kolkata project day). Fix the tests to use the project's local date.

## Week 10: GitHub integration, email queue, date fix, QA canvas polish (Milestone 3)
Weekly tests built: `Week10GitTests` (keys main: branch `feature/PRJ-12-login` + PR title `PRJ-12, WEB-3: fix auth` link PRJ-12 and WEB-3; keys edge: `fixes ABC-5 and PRJ-999 and prj-12 and XPRJ-12` links only PRJ-12; webhook bad signature 401 + replayed delivery id not processed twice; automation main In progress → In review → Ready for QA as GitHub in History; automation edge merged PR on a Done ticket stays Done), `Week10DateEdgeTests` (fake clock 19:00 and 23:59 UTC, Asia/Kolkata = next day; sprint, time and standup), `Week10EmailQueueTests` (priority + 5/min, 10/h limits; 429 backoff), `Week10QaAlignmentTests` (TC numbers, last result, tests passed; finished run locks results), `Week10AccessTests` in Smoke.Security (Developer cannot connect/link/change rules; org B can't see org A's Git data; webhook links never cross orgs), `EndpointWalkTests` walks every new route; specs `integrations-tab.spec.ts`, `ticket-development.spec.ts`, `qa.spec.ts`, `milestones.spec.ts`, `standup.spec.ts`. Deferred:
- Multiple PRs per ticket: one merged + one open (no move), one merged + one closed (moves), draft then ready for review.
- Force-push and rebased commits: same commit message with new SHAs links twice? First-commit time stays the earliest.
- Branch deleted (`delete` event and `push` with `deleted: true`) shows "deleted"; branch recreated.
- Uninstall (`installation` deleted / suspend) and repo removed from the installation: rows, links and Git data removed; re-install.
- Reconciliation job filling a missed webhook (PR opened while the API was down → linked within the hour, automation runs once).
- Installation token expiry: cache expires 5 min early; a 401 from GitHub mid-job; two jobs at once.
- Check runs from several CI apps on one SHA (one failed + one passed → failed; one running → running); commit statuses vs check runs.
- Renamed repo: links and URLs follow the new name.
- Install callback: expired state, state from another user/org, installation already used by another org, user without access to the installation (OAuth check), cancelled install.
- Webhook: body over 5 MB, missing headers, unknown installation, `ping` event, two identical deliveries at the same moment, old delivery (> 24 h).
- Automation with custom workflows missing "In review" / "Ready for QA"; branch rule on; rule toggles for old projects (off) vs new (on).
- Cycle times: Verified reached twice (first stamp kept), PR reopened after merge.
- Email queue: priority order under load (critical overtakes 50 digests), 429 backoff doubling to 60 min, failed after 8 attempts visible in admin, digest spread over the hour, sent rows purged after 7 days, two workers.
- Date fix across the day line for other zones (America/Los_Angeles at 00:30 UTC), DST changes, browser date more than a day off.
- Visual + keyboard pass: Integrations tab, Development section, board Git chip, Releases table + embedded readiness, test case table, Finish run, inline standup draft; light/dark, 390 px.

## Week 11: search, views, saved filters, Drive (Milestone 3)
Weekly tests built: `Week11SearchViewsTests` (ranking main: `PRJ-12` first, `login bug` title-both-words before description-only; calendar drag edge: Viewer patch of due date → 403, date unchanged), `Week11AccessTests` in Smoke.Security (search: org B sees nothing, guest only invited projects and no exact-key leak, archived only with the toggle, private to-dos never; saved view link to a hidden project → 404 with no count/name/title, CSV and views list 404, Viewer can't share), `Week11AttachFromDriveTests` (one blob linked to PRJ-1 and PRJ-2, Used in 2 → 1 → 0, file not trashed), Week 10 files extended (automation target status, email sender lock), `EndpointWalkTests` walks every new route; specs `search.spec.ts` (grouped results + Enter; stale request cancelled), `board.spec.ts` (swimlanes, URL filter), `drive.spec.ts` (From Drive picker), `integrations-tab.spec.ts`. Deferred:
- Typo search with and without `pg_trgm` (projects, people), and the startup warning when it is missing.
- ~~Index drift rebuild~~: not applicable, the search columns are generated by Postgres (DECISIONS #6). Instead: edit a title / description / comment / file name and find it by the new words at once.
- Comment search after the comment is deleted (must not appear) and after an edit.
- Swimlanes with 500 tickets (render time, collapse, drag).
- WIP limit edges: exactly at the limit, over across lanes, limit removed.
- Table CSV export permissions (Viewer, guest, other org) and formula-injection cells, custom field columns, filters applied.
- Timeline without start dates (sprint-start fallback, no sprint, only start, only due), epic roll-up, arrows when the blocker is filtered out.
- Calendar across time zones (due date day vs browser zone), week view, drag between months.
- PDF preview on iPhone Safari (new tab), iframe preview with the production CSP and real Azure storage host.
- Palette keyboard-only use (a11y): focus trap, arrow/Enter/Escape, screen reader announcements of the listbox and groups.
- Saved views: private vs shared visibility, delete by owner vs PM, a shared view after its creator leaves the project.
- Search with 10k tickets (response time, GIN index used), archived toggle on the Search page, date filters.
- Visual + keyboard pass: palette, Search page, view switcher, saved views menu, swimlanes, table resize by keyboard, calendar, timeline, From Drive picker, preview dialog; light/dark, 390 px.

## Week 12: people, admin, workload (Milestone 3)
Weekly tests built: `Week12PeopleTests` (deactivation hands over tickets and the PM role, and is reversible; a team joins a project in one step; the database refuses to change or delete an audit entry), `Week12TwoFactorTests` (password alone gives no session; a recovery code works once), `Week12WorkloadTests` (60 h warns with numbers and is logged; suggestion with a reason; required points; import and undo; team filter), `Week12ExportTests` (built in the background, emailed, gone after 24 h), `Week12AccessTests` in Smoke.Security (deactivated session → 401; mandatory two-factor after 8 days; `=HYPERLINK` exported as text; Members can't open the Admin console; leave reason hidden and org B sees nobody); specs `qr`, `org-tree`, `workload`, `data-tab`, `sign-in`, `board`. Deferred:
- Half-day leave: half the hours that day; one half day next to a holiday.
- Org vs project holidays: project inherits, project has its own, org changes after the project stopped inheriting.
- Org chart loop refused by the server (the web part is tested), also for a loop across three people.
- Last active Owner can't be deactivated or demoted, also when two admins try at the same moment.
- Reactivation: tickets and roles that were handed over stay with the new person; old sessions stay dead.
- Recovery codes: new set makes the old set useless; same code sent twice at the same moment.
- Remembered device: expires after 30 days, ends after a password change and after an admin reset.
- Import dry run with 5,001 rows (refused with a clear message) and with exactly 5,000 (time).
- Import undo after 24 hours (refused), and after an imported ticket got comments, time and files.
- Unknown assignee, two people with the same name, assignee who is not in the project.
- Audit log retention: job deletes only entries past the setting; a setting under 30 days counts as 30.
- Suggestion weights: each weight at 0, ties, everyone over capacity, everyone on leave.
- Capacity with no estimates, weekly hours 0, a sprint with no working days left.
- QR code scanned with Google Authenticator, Microsoft Authenticator and 1Password, light and dark, with a long email address.
- Visual + keyboard pass: every new screen in **both** themes at desktop and 390 px; org chart by keyboard; multi-select menus; import steps with a screen reader.

## Week 13: insights, onboarding, theming, external sign-in (Milestone 3)
Weekly tests built: `Week13InsightsTests`, `Week13SampleTests`, `Week13ThemeTests`, `Week13SecurityLogTests`, `Week13ExternalLoginTests`, `Week13AccessTests` (smoke), and the specs `insights`, `welcome`, `org-theme`, `external`, `qr`, `two-factor-setup`.
- Reopened tickets in cycle time: only the first Done counts, also after several reopenings.
- Tickets that never started: in lead time, not in cycle time; a period with only such tickets.
- Week buckets across time zones: a ticket finished at 23:30 in the project's zone; a zone change on a running project.
- Dashboard layout after a new widget ships: saved layouts stay as they were, the widget is in the library.
- Wizard resume: close the browser on each step, a second admin at the same time.
- Sample deletion while its sprint is active, and while someone else has its board open.
- Preset switch while a person has their own glass levels and light/dark choice.
- Builder fonts: loading on slow 4G, layout shift (CLS), all three fonts, browser without the font.
- Dark contrast: `#9DB8E6` on `#0A0A0B` = 9.83:1; every preset in dark.
- External login: org-mandatory two-factor still applies after Google; a deactivated person; cancel at the provider; the waiting login expires.
- External login: unlink with and without a password; provider account with no email or no verified email.
- External login against **real** Google and Microsoft test apps, behind the production proxy, before switching it on.
- Burst alert: event 4102 reaches Application Insights and the alert fires.
- Visual + keyboard pass: every new screen in **both** themes at desktop and 390 px; customize mode, theme builder and wizard by keyboard and screen reader.

## Public site redesign (24 Dec 2026, branch `landing-redesign`)
Built: `health-demo.spec.ts`. Checked by script in Chromium: 8 sizes, 2 themes, contrast, axe, keyboard.
- Safari and Firefox: glass blur, slider look, the glass rim (mask), sticky header.
- Real phones: scrolling speed with the glass header, menu, consent banner, sliders by touch.
- Screen reader: health score sliders, product tour tabs, FAQ.
- Glass strength 0, 60 and 100 set in the profile, then the public pages.
- Print a legal page.
- Windows high contrast (forced colours).
- App clips (five feature pages, home tabs) in Safari, Firefox and on real phones: it plays, or the still image stays; low power mode shows Play.

## Full app check (25 Dec 2026, branch `ui-audit`)
Built: `shell.spec.ts`, `create-ticket.spec.ts`, and new cases in `my-day.spec.ts`, `projects.spec.ts`, `insights.spec.ts`, `RoleAccessTests`, `TicketCompletenessTests`, `Week12TwoFactorTests`, `Week9NotificationsTests`, `ProjectsTests`. Checked by script in Chromium: 80 screens, 7 widths, both themes, axe, 102 flows.
- Safari, Firefox and real phones: filter bar wrapping, date boxes, side-scrolling tables, app dialogs with the on-screen keyboard.
- Screen reader: capacity cells, lead-time columns, search button on phones.
- New ticket on a sprint board: two sprints open, sprint completed by someone else while the dialog is open, "Create another".
- Save on a deleted row (409): ticket, to-do, milestone, time entry.
- Browser zoom 200 % and larger system text on the board and in tables.
- Guest: every page opened by address, also with no project at all.
- Compare the changed screens with the design canvas, board by board.
- Tablet side menu on a real iPad and Android tablet, portrait and landscape, and with a mouse connected.
- Filters panel: a saved view with hidden filters, and a project with many labels, fields and milestones.

## Project labels and shared filters (25 Dec 2026, branch `labels-and-shared-filters`)
Built: `LabelsAndFiltersTests`, `SharedFilterAccessTests` (always run), `labels.spec.ts`, `filters.spec.ts`, one more case in `ProjectDeleteCascadeTests`. Checked in Chromium with four users: desktop and 390 px, both themes, axe on the new screens.
- Rename or replace a label on a project with thousands of tickets: time taken, and someone saving a ticket at the same moment.
- A person leaves a project, or is deactivated, while a filter is shared with them; the owner of a shared filter is deleted.
- Filter whose first project is archived or deleted; a filter whose sprint, milestone or field was deleted.
- A shared link opened while signed out: sign in, then land on the filter.
- Filter over 20 projects and more than 5000 matches: speed.
- Label list and filter sentence with a screen reader and by keyboard only; Safari, Firefox and real phones (date boxes and lists inside the sentence).
- Copying the link where the browser blocks the clipboard.
