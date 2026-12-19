# Week 5 report (19 Dec 2026)

reviewed: false

## Done
- **Task 0 Beta feedback**: own PR #11 (`beta-update`): Team Lead deletes any file (FR-17.8), CSP names only the configured storage host, `LAUNCH-CHECKLIST.md` marks the beta live and has a Storage section. Folder rename uses a dialog instead of the browser prompt.
- **Task 1 Health score (FR-7.4)**: rule table with all numbers in `HealthConfig` (`HealthRules.cs`), bands 80 / 60, "Not enough data yet". Recomputed on events and hourly, one row per project per day. Shown on the Project health card (clear glass, lines link to Backlog/Board, 30-day trend) and on Portfolio project cards.
- **Task 2 Dashboard (FR-8.2, FR-8.3)**: My team and My reports tabs (filtered on the server, hidden without reports), burn-up chart, blockers by age, sprint points/hours in workload.
- **Task 3 Custom fields (FR-3.6, FR-3.7)**: 7 types per project, required and applies-to, Free max 3 (402), JSONB + GIN, server validation. Fields tab, ticket panel / full page, Create ticket, board filter, delete asks first, restore within 30 days.
- **Task 4 Time**: log "1h 30m" with date and note, edit/delete own (PM anyone's), one timer per user that survives reload, logged vs estimate, Timesheet page (my week by day).

## Checks (all pass)
- Build, lint, `ng build` (initial 120.0 KB gzip), CSP check.
- `Smoke.Security` 21, new: My reports only direct reports; org B can't read org A health; Team Lead file delete; CSP host.
- This week's tests: `HealthScoreTests` 2 (59 Off track, 5), `DashboardScopesTests` 2, `TimeTrackingTests` 2, `CustomFieldsTests` 2, `custom-fields.spec.ts` 2, `time.spec.ts` 2.
- UI check: health card, dashboard Project tab, Fields tab, time log, Timesheet; dark desktop and light 390 px, no sideways scroll. Timer kept after reload.

## Decisions
#1–#20 in `DECISIONS.md`. Worth a look:
- #2: two PRs (merge #11 first).
- #8: **please confirm the health numbers** in `HealthConfig`.
- #9: what counts as slip, scope added, verified and reopened.
- #14–#15: custom field and time rules.

## Blockers (need the owner)
1. Deploy weeks 3–5, then run the Step 6 storage checks on the live URL (`LAUNCH-CHECKLIST.md` §4).
2. OK for an image package if you want resized thumbnails.

## Placeholders
- Resized thumbnails; custom field purge after 30 days.
- Cycle time, milestones, Deep dive, Customize dashboard.
- Timesheet reports, approvals, export, team view.

## Test phase
Deferred cases are in `docs/TEST-PLAN.md` under "Week 5": perfect sprint → 100, no data, 0 verified, slip exactly 10, band edges, hours mode, Free 4th field → 402, required field → 400, timer reload, Developer editing another's time → 403.

## Not checked
- Live Azure (not deployed). Real phones. Full suites. Health card with a running sprint in the browser (covered by the unit tests only).

## Next
Run `graphify update .` (new endpoints and migrations). Go-live check on 30 Dec, beta on 31 Dec.
