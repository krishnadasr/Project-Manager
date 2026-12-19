# Week 3 build plan: sprints and backlog
Phase 3 Develop · Starts after Milestone 1 is deployed (earlier than the planned 1 Jan) · about 3 h/day
Mode: autonomous · Owner review: once, at the end (PR)

**Goal of the week.** Teams can plan work in sprints: a backlog, create/start/complete sprints with carry-over, the Sprints and Estimation tabs in Project settings, the Edit sprint dialog, and a burndown. The "Coming in January" placeholders for these go away.

Read first: `CLAUDE.md`, `docs/MILESTONE-1-PLAN.md` report and `docs/TEST-PLAN.md`. Branch: `week-3` from `main` (after the Milestone 1 PR is merged). Add `week-3` to `.claude/settings.json` push rules.

Testing (owner's rule): only this week's test files + `Smoke.Security`. No full suite. Sprint date maths is core logic, so it gets the required-tests table below.

---

## Task 0: Beta feedback and Milestone 1 follow-ups
- **Before the beta deploy (own small PR, first):** mobile More page per the canvas (Profile, Projects, Backlog, Notifications, Search, Sign out), so phones can reach Profile. Delete the `*-alt` entries with local temp paths from `.claude/launch.json`.
- **$0 Azure deploy shape (owner goal, 19 Dec):** ONE Container App (Consumption, min 0 / max 1 replica) that serves the built Angular SPA from `wwwroot` AND the API, same origin (keeps cookie auth + CSRF from DECISIONS #26-27 working, no SWA Standard needed). Outbox worker runs as a hosted BackgroundService inside it for the beta. In-process SignalR. Images on GitHub Container Registry (not ACR). PostgreSQL Flexible B1MS (free 12 months), backups on. Secrets as Container Apps secrets; data-protection keys encrypted with a certificate held as a secret (replaces #37). Log Analytics daily cap 0.1 GB. Use ReadyToRun to shorten cold start. Keep the separate worker/SWA setup documented for later.
- Read PR comments and the beta feedback list; fix "should fix" items from LAUNCH-CHECKLIST.md. Anything bigger goes to DECISIONS.md as "later".
- Hotfixes to production only through a PR the owner merges.

## Task 1: Sprint settings tab (FR-3.7, FR-5.5)
- Default length: 1, 2, 3 or 4 weeks, or custom 3 to 42 days. Start day of week. Working days (Mon to Fri default) and holiday list. Naming pattern (`Sprint {n}`). Carry-over rule for unfinished tickets (move to next sprint / back to backlog / ask).
- Only PM (and Org Owner/Admin) can edit; Developer/Viewer read-only (add to Smoke.Security).

## Task 2: Estimation tab (FR-3.8)
- Mode: story points, hours, or both (default both). Point scale: Fibonacci (1, 2, 3, 5, 8, 13), linear, or T-shirt mapped to points. Changing the scale keeps old values and flags them.

## Task 3: Backlog and sprint planning (FR-5)
- Backlog screen: ranked list, drag to reorder, drag into a planned sprint, totals per sprint (points and hours) vs capacity.
- Sprint lifecycle: Planned → Active (one active sprint per project in v1) → Completed. Start sprint, complete sprint with carry-over dialog.
- Edit sprint dialog (name, goal, length, start/end dates, status) per the EditSprint board; mobile Backlog + EditSprint sheet.
- Board filters to the active sprint by default once sprints exist.

## Task 4: Burndown + dashboard hook
- Burndown for the active sprint: ideal line across working days, actual remaining points (or hours) per day from ticket history (outbox events).
- Sprint progress widget on the Project dashboard scope.

## Required tests (sprint date maths; values computed)
Smoke tests built this week (main + edge):

| Case | Input | Expected |
|---|---|---|
| Main | Start Wed 6 Jan 2027, length 3 weeks | End Tue 26 Jan 2027, 15 working days |
| Edge | Same, holiday 26 Jan 2027 | End Tue 26 Jan 2027, 14 working days |

Append to `docs/TEST-PLAN.md` for the Milestone 2 pass:

| Case | Input | Expected |
|---|---|---|
| 2 weeks | Start Mon 4 Jan 2027 | End Sun 17 Jan 2027, 10 working days |
| Custom min | Start Fri 8 Jan 2027, 3 days | End Sun 10 Jan 2027 |
| Custom limits | 2 days or 43 days | Rejected (allowed 3 to 42) |
| Burndown ideal | 30 points, 10 working days | 3 points per working day, flat on weekends |
| Carry-over | 2 unfinished tickets, rule "next sprint" | Both in next sprint, original sprint keeps history |
| One active | Start a 2nd sprint while one is active | Rejected with a clear message |

## Checks and handover
- Fast checks + this week's test files + Smoke.Security. UI check of Backlog, Edit sprint, Sprints and Estimation tabs (light/dark, 390 px).
- `docs/week-3/REPORT.md`, push `week-3`, PR "Week 3: sprints and backlog".

## Not in Week 3
Attachments and Drive (Week 4), health score, Fields tab, time tracking (Week 5), billing, landing page.

## Owner actions this week
- Collect beta feedback (a shared form or a channel) and forward the top issues.
- Start choosing the billing provider (needed before Week 7).

## Prompt to start Claude Code
> Read CLAUDE.md, docs/week-3/PLAN.md and the Milestone 1 report. Create branch `week-3`. Do Tasks 0 to 4 without stopping. Run only this week's test files + Smoke.Security; build the two sprint-date smoke tests exactly as in the table and append the rest to TEST-PLAN.md. Log decisions, write REPORT.md, push and open one PR.
