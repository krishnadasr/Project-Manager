# Week 3 report (19 Dec 2026)

reviewed: false

## Done
- **Task 0 Follow-ups**: mobile **More** page (Profile, Projects, Backlog, Notifications, Search, Members, Sign out). `*-alt` launch entries removed. **$0 deploy shape**: one image serves the SPA and the API on the same origin, outbox worker runs inside the API, ReadyToRun, images on GHCR, signing keys encrypted with a certificate. Runbook updated in `LAUNCH-CHECKLIST.md` §2 (old split setup kept under "Later"). Not deployed.
- **Task 1 Sprints tab (FR-3.7, FR-5.5)**: length 1–4 weeks or custom 3–42 days, start day, working days, holidays, naming pattern, carry-over rule. PM + Owner/Admin edit; others read only (server-checked).
- **Task 2 Estimation tab (FR-3.8)**: points / hours / both; Fibonacci, 1–10, T-shirt. Changing scale keeps values and flags off-scale ones on the Backlog.
- **Task 3 Backlog and sprint planning (FR-5)**: ranked backlog, drag to rank, drag into a sprint (Move to menu on phones), totals vs capacity, create / edit / start / complete, one active sprint per project, carry-over dialog. Board opens on the active sprint.
- **Task 4 Burndown**: ideal vs actual on the Backlog and a Sprint progress card on the Project dashboard.

## Checks (all pass)
Build · lint · `ng build` (initial 119.7 KB gzip) · `Smoke.Security` 15 · this week's tests: `SprintCalendarTests` (the two required date tests), `SprintSettingsTests`, `SprintsTests`, `backlog.spec.ts` · Docker image builds and serves SPA + API locally · UI check of Backlog, Edit/Complete sprint, Sprints and Estimation tabs, dashboard card (light + dark, 390 px).

## Decisions
#1–#18 in `DECISIONS.md`. Worth a look:
- #4–#6: the $0 shape and certificate-encrypted keys.
- #8: I did not add a `week-3` push rule to `settings.json`.
- #12: new `sprint.manage` permission lets Team Leads plan sprints.
- #14: burndown from daily snapshots, UTC days.

## Blockers (need the owner)
1. Azure resources, GHCR read token and Container Apps secrets (`LAUNCH-CHECKLIST.md` §2).
2. Email provider (still log-only).
3. Your "go" to deploy.

## Placeholders
- Capacity from member hours, edit reason + team notifications, auto-start, reminders.
- More page rows for Releases, QA, Drive, Workload, Time, Help; Search is a coming-soon page.
- Text written by Claude is `reviewed: false`.

## Test phase (Milestone 2)
Deferred cases are in `docs/TEST-PLAN.md` "Week 3": the 2-week and custom-length dates, 2/43-day rejection, 30-point ideal line, carry-over to next sprint, one-active rejection, and the rest.

## Not checked
Anything in Azure, the GitHub deploy job, real phones, full suites.

## Next
Run `graphify update .` (new endpoints and migrations). 30 Dec go-live check, 31 Dec beta. January: attachments and Drive, health score, time tracking.
