# Week 5 build plan: health score, dashboard scopes, custom fields, light time tracking
Phase 3 Develop · Starts after the Weeks 3+4 beta update is shipped · about 3 h/day
Mode: autonomous · Owner review: once, at the end (PR)

**Goal of the week.** Managers get the explainable **Project health score** (FR-7.4, FR-8.3) and the remaining dashboard scopes. PMs get the **Fields** settings tab (custom fields, Free max 3). Everyone can **log time** on tickets (light time tracking; full timesheet reports come later).

Read first: `CLAUDE.md`, `docs/week-4/REPORT.md` + `DECISIONS.md`, `BETA-CHECKS-REPORT.md`. Branch: `week-5` from `main`. Add the `week-5` push rule.

Testing (owner's rule): only this week's test files + `Smoke.Security`. The health score is core logic, so it gets the required-tests table below.

---

## Task 0: Beta feedback + follow-ups
- **First, as its own small PR on `beta-update` and deployed before the rest:** do Step 0 of `BETA-UPDATE-DEPLOY.md`.
  - DECISIONS #12 → FR-17.8: Team Lead and PM can delete any file and manage folders.
  - The CSP allows the blob host, read from config.
  - LAUNCH-CHECKLIST: the beta is live, and it gets a Storage section.
- Then run the Step 6 storage checks on the live URL, if they haven't run yet.
- Fix anything "should fix" from the beta checks report and first beta feedback. Bigger items go in DECISIONS as "later".
- Placeholders from Week 4 that are cheap: resized thumbnails (generated on confirm, stored as a second blob), proper rename dialog instead of browser prompt.

## Task 1: Project health score (FR-7.4, FR-8.3, FR-14.4)
Rule-based, 0 to 100, always shows *why*. **Proposed rule (owner to confirm in the PR; all numbers in one config):**

Score = 100 − the deductions below, never below 0.

| Factor | Measure | Deduction |
|---|---|---|
| Schedule slip | `slip = (actual remaining − ideal remaining) ÷ committed × 100` in the active sprint (points, or hours if the project uses hours) | `slip − 10`, rounded, min 0, max 30 |
| Blocker age | tickets blocked for more than 3 days | 4 each, max 20 |
| Reopen rate | reopened ÷ verified in the last 14 days × 100 | half the rate, rounded, max 20 |
| Scope change | points added after sprint start ÷ committed × 100 | `(change − 10) ÷ 2`, rounded, min 0, max 25 |

- Bands: 80 to 100 **Healthy**, 60 to 79 **At risk**, below 60 **Off track**. Colours come from the tokens.
- Each deduction shows as a line, e.g. "−16: 4 tickets blocked over 3 days", with a link to the filtered list.
- Projects with no active sprint and fewer than 5 open tickets show **"Not enough data yet"**, not 100.
- Computed by the worker on ticket and sprint events and every night (project time zone). Stored in a `project_health` table, and the dashboard reads that table. Keep a daily history for the trend line.
- Show it on: the Project health card (clear glass), Portfolio cards, and the Project dashboard scope.

## Task 2: Remaining dashboard scopes (FR-8)
- **My team** (managers via the manager line): workload per person (points or hours in the active sprints), blocked items, overdue.
- **My reports**: the same for the user's direct reports only. Server-checked through the manager line.
- Add a **burn-up** widget and **blockers by age**. Cycle time, milestones, Deep dive and Customize stay for later (log it).

## Task 3: Fields tab: custom fields (FR-3.6, FR-3.7)
- Field types: text, number, date, single select, multi select, user, checkbox.
- Fields are per project. Each has required/optional and the ticket types it applies to.
- **Free plan: max 3 custom fields per project** (confirmed). The 4th gets an upgrade message. Pro and Business have no limit (config).
- Fields show in the ticket panel, the full page and Create ticket, and in board/list filters. They are stored as JSONB with a GIN index, validated on the server against the field definition.
- Deleting a field asks first. Values stay hidden for 30 days, so a restore is possible.

## Task 4: Light time tracking
- Log time on a ticket: duration (e.g. `1h 30m`), date, and an optional note. You can edit or delete your own entries. The PM can edit anyone's.
- An optional start/stop timer, one running at a time per user, which survives a page reload.
- The ticket shows logged vs estimate (hours).
- **Time** page (desktop + mobile, per the canvas): my entries this week, grouped by day.
- No timesheet approvals, exports or reports yet (log it).

## Required tests (values computed with code)
Smoke tests built this week:

| Case | Input | Expected |
|---|---|---|
| Main | committed 30, ideal remaining 15, actual remaining 21, 4 blocked > 3 days, 2 of 10 verified reopened, 6 points added | deductions 10 + 16 + 10 + 5, **score 59, Off track** |
| Edge | committed 30, ideal remaining 15, actual remaining 30, 10 blocked, 10 of 10 reopened, 30 added | all at their caps (30 + 20 + 20 + 25), **score 5** |

Append to `docs/TEST-PLAN.md`: perfect sprint → 100 Healthy; no data → "Not enough data yet"; 0 verified → reopen deduction 0 (no divide by zero); slip exactly 10 → 0; band edges 80/79 and 60/59; hours mode; Free 4th custom field rejected; required field missing on create → 400; timer survives reload; editing another person's time entry as a Developer → 403.

## Checks and handover
- Fast checks + this week's test files + `Smoke.Security` (add: My reports shows only direct reports; org B cannot read org A health).
- UI check: health card, dashboard scopes, Fields tab, Time page and time-log panel, in light and dark at 390 px.
- `docs/week-5/REPORT.md`, push `week-5`, PR "Week 5: health score, dashboard scopes, custom fields, time tracking".

## Not in Week 5
Landing page and legal pages (Week 6, with the Milestone 2 full test pass), billing (Week 7), timesheet reports, AI health insights, malware scanning.

## Owner actions this week
- Confirm or adjust the health score numbers in the PR (one config file).
- Keep collecting beta feedback, and book a 15-min call with each team lead.
- Start on the brand name and the billing provider (both needed before Week 7).

## Prompt to start Claude Code
> Read CLAUDE.md, docs/week-5/PLAN.md and last week's REPORT.md/DECISIONS.md. Create branch `week-5` and add its push rule. Do Tasks 0 to 4 without stopping. Build the two health-score smoke tests exactly as in the table, and keep all score numbers in one config. Run only this week's test files + Smoke.Security. Log decisions, write REPORT.md, push and open one PR.
