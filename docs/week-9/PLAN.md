# Week 9 build plan: QA module, notifications, blocker escalation, async standup
Phase 3 Develop · Starts after the Week 8 PR is merged · about 3 h/day
Mode: autonomous · Owner review: once at the end (PR)

**Goal of the week:**
- Testers get a real QA module: test cases, test runs, one-click bug from a failed test, and release readiness (FR-14).
- Everyone controls their notifications and gets a daily digest (FR-10).
- Old blockers escalate automatically (FR-7.2).
- My Day turns into an async standup (FR-9.4).

**Read first:**
- `CLAUDE.md`
- `docs/week-8/REPORT.md` + DECISIONS
- `REMAINING-DEVELOPMENT.md` (Week 9 rows)
- the requirements doc: FR-7.2, FR-9.4, FR-10, FR-14
- the canvas boards TestRun, Standup and Notifications (desktop + mobile)

**Branch:** `week-9` from `main`. Add its push rule.

**First step:** check the Week 9 rows against the code. Skip what already exists and log it. The Week 2 QA Pass/Fail is the starting point for Task 1.

**Testing (owner's rule):** only this week's test files + `Smoke.Security`. The escalation timing and the pass-rate numbers are core logic, so they get the required-tests table below.

---

## Task 0: Week 8 follow-ups
- Read the Week 8 PR comments and fix the open items.
- Update `REMAINING-DEVELOPMENT.md`: mark the Week 8 rows done or partial.
- **Bundle (carried over from Week 8):**
  - The app's initial bundle is still 138 kB gzip (527 kB raw). It was 120 kB before Week 7, and the lazy marketing shell only saved 5 kB raw.
  - Run a source-map analysis of the initial chunk, and name the top 5 additions since Week 7 (likely suspects: consent/GA, SSR hydration, rich-text, date libs).
  - Move what the app doesn't need on first paint into lazy chunks. Target ≤ 125 kB gzip. Log the before/after table in DECISIONS.
  - If the size can't come down without a bigger refactor, log why and stop there. Don't change behaviour.
- **UI check gaps from Week 8:** check the screens that week only covered in one theme. That means My Day in dark desktop and light 390, milestones in light, and the Epic panel and bulk bar at 390.

## Task 1: QA module (FR-14)
**QA states (FR-14.4)**
- Add **In QA**, **Verified** and **Reopened** to the default workflow, under the matching categories.
- Migrate existing projects without breaking custom workflows. Insert the states only where Ready for QA exists, and log any project that was skipped.
- The Week 2 Pass/Fail maps as follows:
  - Pass → Verified.
  - Fail → Reopened, with a note. Reopened → In progress happens when someone picks the ticket up.
- Reopen count = moves into Reopened (or out of Done, as today). The health score keeps using it, so check that `HealthCalculator` still gives the same numbers for the Week 5 tests.

**Test cases (FR-14.1)**
- Per project: title, preconditions, steps (ordered), expected result, priority, tags. Linked to one or more stories.
- Organise them in suites (folders).
- Reusable: editing a case creates a new version, and past runs keep the version they used.

**Test runs (FR-14.2)**
- Create a run for a sprint or a release (milestone). Pick cases by suite, tag or linked stories.
- Each case result is pass / fail / blocked / skipped, with who, when, a comment and attachments (reuse Files).
- A run's progress shows how many cases are not run, passed, failed, blocked and skipped. **Pass rate = passed ÷ (total − skipped)**, with "not run" counted in that denominator, and shown with one decimal.

**Failed test → bug (FR-14.3)**
- One click creates a Bug with these fields pre-filled:
  - steps from the case
  - expected result, and the actual result from the comment
  - environment from the run
  - severity from the case priority
  - a link to the story
- The bug is linked back to the run result.

**Release readiness (FR-14.5)**
- A view per release with:
  - open bugs by severity
  - the latest run's pass rate
  - the count of stories not Verified
- A simple verdict: **Ready**, **At risk** or **Not ready**. The thresholds sit in config: Not ready if any open Critical bug or pass rate < 80%; At risk if pass rate < 95% or any open High bug.

**Permissions**
- Tester and Team Lead create and edit cases and runs.
- Developer can view and comment.
- Viewer can view only.
- All checked on the server.

**Screens:** Test cases list and editor, Test run (desktop + mobile per the canvas TestRun board), and Release readiness.

## Task 2: Notifications complete (FR-10)
- **Events (FR-10.2):**
  - assigned
  - mentioned (exists)
  - status changed on a watched ticket (uses the Week 8 watchers)
  - blocker escalated (Task 3)
  - due soon: 24 h before the due date, in the user's time zone
  - overdue: once, the morning after
  - test run assigned
  - QA failed on my ticket
- **Preferences (FR-10.1):** a grid of event × channel (in-app, email, digest) in Profile → Notifications. Defaults are sensible: email only for mentions, assigned and escalations. Unsubscribe links in every email go straight to that one setting (signed token, no login needed).
- **Daily digest:**
  - Sent at 08:00 in the user's time zone, on their working days only.
  - Includes only the events set to "digest" since the last digest. Nothing to report means no email.
  - The worker job is idempotent per user per day: it runs hourly and sends to the users whose 08:00 has passed.
- **No duplicates:** one event becomes one notification per user, even when the user is both a watcher and the assignee.
- **Batching:** more than 5 events on the same ticket within 10 minutes become one in-app item ("5 updates on PRJ-12").

## Task 3: Blocker auto-escalation (FR-7.2)
- Project setting (General or Workflow tab): escalate after **N working days blocked** (default 2), using the project's working days, holidays and time zone.
- **Level 1 at N working days:** notify the assignee's Team Lead (or the project PM if there is none). The ticket gets an "Escalated" badge.
- **Level 2 at 2N working days:** notify the PM. The ticket shows red on the Pulse strip and in Portfolio blockers.
- Unblocking clears the escalation. Re-blocking starts a new clock.
- The worker checks every hour. Each level fires once per blocked period, idempotently.

## Task 4: Async standup (FR-9.4)
- End of day (default 17:30 user time; the user can change it, or turn it off):
  - My Day offers "Write today's update".
  - It is pre-filled with **Done today** (tickets moved to Done/Verified today, and time logged), **Next** (the Today bucket for tomorrow, plus In progress) and **Blockers** (my blocked tickets).
  - The user edits it and posts.
- **Standup page per project/team** (canvas Standup board):
  - today's updates, missing people, and blockers highlighted
  - a date picker for past days
- Private to-dos are **never** included unless the user types them in.
- Optional digest: the team lead gets the team's updates in the next morning's digest.

## Required tests (values computed with code)
Smoke tests built this week:

| Case | Input | Expected |
|---|---|---|
| Escalation (main) | Blocked Fri 15 Jan 2027 10:00 (project time), N = 2, Mon–Fri working days | Level 1 at **Tue 19 Jan 2027 10:00**; level 2 at **Thu 21 Jan 2027 10:00** |
| Escalation (edge) | Same, with holiday Mon 18 Jan 2027 | Level 1 at **Wed 20 Jan 2027 10:00** |
| Pass rate (main) | 20 cases: 15 pass, 3 fail, 1 blocked, 1 skipped | **78.9%**; verdict **Not ready** (< 80%) |
| Digest (edge) | User in Asia/Kolkata, worker runs hourly | Exactly one digest per day after 08:00 IST; none when there are no events |
| Private (security) | Async standup pre-fill and team standup page | Never contain private to-dos |

Append to `docs/TEST-PLAN.md` (Milestone 3):
- case versioning in old runs
- failed → bug pre-fill fields
- QA state migration on custom workflows
- unsubscribe token expiry
- batching window edges
- due-soon across DST time zones
- unblock and re-block clock reset
- standup with no activity
- readiness thresholds at 80% and 95% exactly
- Viewer can't create runs

## Checks and handover
- Fast checks + this week's test files + `Smoke.Security`. Add: Developer cannot edit test cases; org B cannot read org A's runs.
- UI check (light and dark, 390 px): test cases, test run, readiness, notification preferences, standup, the escalated badge.
- `docs/week-9/REPORT.md`. Push `week-9`, then open the PR "Week 9: QA module, notifications, escalation, standup".

## Not in Week 9
Git integration (Week 10), search and views (Week 11), people/admin/workload (Week 12), insights/onboarding/theming (Week 13). Billing comes last.

## Owner actions
- Check the email sender's daily limit before the digest goes live. Digests multiply the email volume, though at about $0.00025 per email the cost stays near zero.
- Confirm the readiness thresholds (80% / 95%) and the escalation default (2 working days) in the PR.

## Prompt to start Claude Code
> Read CLAUDE.md, docs/week-9/PLAN.md, REMAINING-DEVELOPMENT.md and last week's REPORT.md/DECISIONS.md. Create branch `week-9` and add its push rule. Check the Week 9 rows against the code first and skip what exists. Do Tasks 0 to 4 without stopping. Build the required smoke tests exactly as in the table and keep thresholds in config. Run only this week's test files + Smoke.Security. Log decisions, write REPORT.md, push and open one PR. Do not deploy.
