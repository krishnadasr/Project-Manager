# Week 2 report (19 Dec 2026)

reviewed: false

## Done
- **Task 0 Follow-ups**: Week 1 PR had no open review items. Your uncommitted theme work (darker light borders, theme cross-fade) went in as its own commit. The `/` blank-page fix (PR #2) is merged.
- **Task 1 Board and List (FR-5)**: drag-drop with ordering, WIP counts, filters and search, list sort + inline status, mobile columns with a "Move to" menu.
- **Task 2 Comments and notifications (FR-6, FR-9, FR-10)**: comments with @mentions, notification rows written by the worker, a live bell over SignalR, the Notifications page, and email for mentions.
- **Task 3 My Day (FR-7, FR-9.1)**: blocked flag with a reason and a "blocked by" link, QA Pass/Fail (Fail goes back to In progress with a note), real Pulse counts, and the home rule: managers land on the Dashboard, everyone else on My Day.
- **Task 4 Super Dashboard (FR-8) + Appearance (FR-18.2)**: Portfolio / My work / Project scopes. Widgets: headline counts, per-project bars, status breakdown, blockers, overdue/due soon, workload, recent activity. Profile page: theme switch, glass sliders, presets, Reset.
- **Task 5 Milestone test pass**: full suites, must-for-beta cases, Playwright E2E (Chromium + WebKit), axe, Lighthouse, security basics. Fixed 3 beta blockers and 5 should-fix issues. Details in `docs/LAUNCH-CHECKLIST.md`.
- **Task 6 Deploy prep (not deployed)**: beta invite codes, signing keys in PostgreSQL, migrate on start, readiness probe, SWA config with CSP, deploy order worker → API → SPA, runbook.

## Checks (all pass)
`dotnet test` 39 (9 projects) · `Smoke.Security` 12 · `ng test` 17 · lint · build (initial 118.9 KB gzip) · CSP hash check · E2E 2/2 browsers · axe 0 violations (6 screens × light/dark × desktop/390 px) · Lighthouse mobile 95–97 · API Docker image builds and starts.

## Decisions
#2–#42 in `DECISIONS.md`. Worth a look:
- #23–25: dashboard scope and which widgets wait for January.
- #33: the API trusts the ingress's forwarded headers.
- #36: beta invite codes.
- #37: signing keys in the DB, unencrypted for now.
- #42: no new runtime packages added without your OK.

## Blockers (need the owner)
1. **Email provider**: today emails only go to the log, so verify and invite emails won't reach anyone in the cloud.
2. **Azure resources and secrets**, SWA Standard with the API as linked backend, and repo deploy variables.
3. OK or no for App Insights, Azure SignalR and Key Vault key wrapping.
4. Your **"go"** to deploy.

Full list: `docs/LAUNCH-CHECKLIST.md` §3.

## Placeholders
- Health score, burn-up, cycle time, milestones, Deep dive, Customize, My team / My reports (January).
- My Day: Today / This week / Later and private to-dos.
- Profile fields (name, time zone, capacity, notifications, 2FA).
- The More page (so phones reach Profile only by URL for now).
- Text written by Claude is `reviewed: false`.

## Not checked
- Anything in the cloud.
- Real phones (iPhone Safari, Android Chrome).
- E2E in CI.
- Lighthouse on the real host.

These are in the go-live check in `LAUNCH-CHECKLIST.md`.

## Housekeeping
`.claude/launch.json` has `*-alt` dev entries with paths to my local temp folder (DECISIONS #8). Delete them if you don't want them.

## Next
- 30 Dec: go-live check with you, then deploy on your "go".
- 31 Dec: invite the beta teams.
- January: sprints and backlog, attachments and Drive, health score, time tracking.
