# Week 9 report: QA, notifications, escalation, standup (21 Dec 2026)

reviewed: false · Branch `week-9` · Not deployed

## Done
- **Task 0**: no open PR comments; REMAINING-DEVELOPMENT updated (Weeks 8 and 9 marked done). Bundle: app shell lazy-loaded, initial **138.1 → 109.5 kB gzip** (402.6 kB raw, under the 125 kB target and the 500 kB budget). Week 8 UI gaps checked (My Day dark desktop + light 390, milestones light, Epic panel and bulk bar at 390): no defects.
- **Task 1 FR-14 QA**: suites, test cases with versions, runs from suites/tags/stories, pass/fail/blocked/skip with note and attachments, failed → prefilled linked bug, In QA / Verified / Reopened states (existing projects upgraded once), release readiness with thresholds in config (80/95). Screens: QA cases + runs, test run (desktop + phone), release readiness.
- **Task 2 FR-10 Notifications**: 10 event types, event × channel preferences in Profile → Notifications, signed unsubscribe links (no sign-in), daily digest 08:00 in the user's time zone on working days (hourly, idempotent), no duplicates, batching over 5 in 10 min.
- **Task 3 FR-7.2 Escalation**: per-project N (default 2); L1 → Team Leads at N working days, L2 → PMs at 2N; badges on ticket, board, standup; red Escalated pill on Pulse; unblock clears.
- **Task 4 FR-9.4 Standup**: end-of-day prompt on My Day (default 17:30), prefilled Done / Next / Blockers (never private to-dos), standup page per project with updates, who's missing, blockers and a date picker; leads get it in their digest.

## Checks
| Check | Result |
|---|---|
| `dotnet build` | 0 errors, 0 warnings |
| `Smoke.Security` | 40/40 pass (incl. `Week9AccessTests`) |
| Tickets tests (Week 9 + changed Blockers/TicketRulesBacklog) | 21/21 pass |
| Notifications tests | 5/5 pass |
| Projects tests (incl. `QaStatesUpgradeTests`) | 32/32 pass |
| `ng test` qa, notifications, standup, my-day, milestones, board, projects, tickets | 24/24 pass |
| `npm run lint` | pass |
| `ng build` | 402.6 kB raw / 109.5 kB gzip, no budget warning |
| UI check | QA cases + editor, test run, readiness, standup, profile notifications, My Day prompt, escalated chip/badge/Pulse: dark desktop and light 390. Fixed: standup name/time spacing, board card chip overflow, profile link now anchors to Notifications. |

Required smoke tests built exactly as in the plan table (escalation main + holiday edge, pass rate 78.9% Not ready, digest Asia/Kolkata edge, private to-dos).

## Decisions
27 in `DECISIONS.md`. Needs you: **#10 thresholds 80/95**, **#20 escalation default 2**. Canvas differences logged in #13 and #24 (case table with IDs/last result, "Finish run", readiness inside Releases, inline standup draft); proposed for Week 10 polish.

## Known issues
- Two pre-existing tests (`SprintsTests`, `TimeBacklogTests`) fail between 18:30 and 24:00 UTC (UTC vs Asia/Kolkata date). Also fail on `main`; not changed; listed in TEST-PLAN.

## Needs you
- Email provider daily sending limit: digests and instant emails now go out for 10 event types. Check the limit fits the beta.
- Confirm readiness thresholds 80/95 and escalation default 2.
- Optional: set `Notifications:UnsubscribeKey` in Key Vault (otherwise derived from the DB connection string).
- Run `graphify update .` (new tables, endpoints and migrations).
- Apply the three `Week9QaNotificationsStandup` migrations when you deploy (Projects, Tickets, Notifications).

## Test phase
Added "Week 9" to `docs/TEST-PLAN.md` (versioning, bug prefill, state migration, token expiry, batching edges, DST, re-block clock, empty standup, threshold edges, Viewer runs, two workers, visual pass, the date flake).

## Next week
Per `docs/REMAINING-DEVELOPMENT.md` (Week 10: Git FR-15), plus the canvas alignments above.
