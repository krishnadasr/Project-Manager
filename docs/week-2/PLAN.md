# Week 2 build plan: board, collaboration, My Day, dashboard, v0.1 release
Phase 3 Develop → Milestone 1 test pass → Deploy · Thu 24 Dec to Thu 31 Dec 2026 · about 3 h/day
Mode: autonomous · Owner review: the PR, then the go-live check on 30 Dec

**Goal of the week.** Finish the beta feature set, run the first **full** test pass (milestone 1), and put private beta v0.1 live on 31 Dec.

Read first: `CLAUDE.md`, `docs/week-1/REPORT.md` and `DECISIONS.md`. Branch: `week-2` from `main` (or from `week-1` if not merged; say so in the report).

Testing 24 to 28 Dec: only this week's test files + `Smoke.Security`. Full testing happens on 29 Dec only.

---

## Task 0: Week 1 follow-ups (Thu 24)
- Read PR comments (`gh pr view`), fix open items, keep approved content.

## Task 1: Board and list (Thu 24, Fri 25 buffer) (FR-5 partial)
- Board with the project's workflow columns, drag-drop (CDK) with optimistic update, WIP count per column, filters (assignee, type, label), quick search.
- List view with sorting and inline status change.
- Mobile Board screen (column swipe).
- Test file: `board.spec.ts` + `MoveTicketTests.cs`: move ticket changes status (main); Viewer cannot move (edge, also in Smoke.Security).

## Task 2: Comments, mentions, notifications (Sat 26) (FR-6, FR-9 partial)
- Comments on tickets, @mentions (project members only), edit/delete own.
- Outbox event → worker → notification rows → SignalR push; bell with count, Notifications page and mobile screen; mark read / all read.
- Email for mentions only (beta), using the account from Week 1.
- Test file: `CommentsTests.cs`, `NotificationsTests.cs`: mention creates one notification (main); mention of a non-member is ignored (edge).

## Task 3: My Day, blockers and QA states (Sun 27) (FR-7, FR-10 partial)
- My Day home for Developers/Testers: my open tickets, due today, blocked, in review, ready for QA.
- Blocked flag with reason + "blocked by" ticket link; blocker shows in Pulse strip.
- QA states: Ready for QA → Pass / Fail (Fail returns to In progress with a note).
- Home routing: My Day for devs/testers, Dashboard for managers/leads.
- Test file: `my-day.spec.ts`, `BlockersTests.cs`.

## Task 4: Super Dashboard (Mon 28) (FR-8 partial)
- Portfolio scope first (design boards DesignDashLight/Dark), then Project and My work scopes if time allows; My team and My reports scopes go to January if not done.
- Widgets from real data: status counts, blocked list, overdue, workload by person, recent activity. Health score is January.
- **Profile > Appearance:** theme switch + personal glass sliders (cards, buttons, presets Off/Subtle/Standard/Strong, Reset to default) (FR-18.2 personal override).
- Test file: `DashboardQueriesTests.cs` (counts computed correctly for a seeded project; empty project shows zeros), `glass.spec.ts` (level → CSS vars; reduced transparency → 0).

## Task 5: Milestone 1 test pass (Tue 29) — FULL testing, only here
- Full unit suite: `dotnet test` and `ng test` (all files).
- Build the "must for beta" cases from `docs/TEST-PLAN.md` (auth, permissions, tenant isolation, ticket numbering, invites limit).
- E2E (Playwright, Chromium + WebKit): sign up → create project → create ticket → move on board → comment with mention → see notification.
- Quick a11y (axe) and Lighthouse on Sign in, My Day, Board, Dashboard. Mobile check at 390 px.
- Security basics: headers, cookies (Secure, HttpOnly, SameSite), rate limits, no secrets in the bundle.
- Fix by severity (blocks beta → should fix → later). Re-run only what fixes touched. Write `docs/LAUNCH-CHECKLIST.md`.

## Task 6: Deploy (Wed 30) and go live (Thu 31)
- Run migrations on Azure PostgreSQL, deploy API + worker (Container Apps) and SPA (Static Web Apps), HTTPS, health checks, App Insights.
- Seed: none. Beta sign-up by invite code only.
- Go-live gate with the owner on 30 Dec. Invite beta teams on 31 Dec.

## Checks and handover
- 24 to 28 Dec: fast checks only. 29 Dec: full pass as above.
- `docs/week-2/REPORT.md`, push `week-2`, PR "Week 2: board, collaboration, My Day, dashboard, v0.1".

## Not in Week 2 (January)
Sprints and backlog (incl. Sprints/Fields/Estimation settings tabs and Edit sprint), attachments and Project Drive, health score, time tracking, test runs, async standup, CSV import, theme presets/builder, billing, landing page.

## Owner actions this week
- Confirm Azure secrets work for the deploy (by 28 Dec).
- Send invite codes to 2 to 3 beta teams (31 Dec).
- Write a short beta welcome note (I can draft it).
- 30 Dec: go-live check (about 30 min).

## Prompt to start Claude Code
> Read CLAUDE.md, docs/week-2/PLAN.md and last week's REPORT.md/DECISIONS.md. Create branch `week-2`. Do Tasks 0 to 4 without stopping, running only each area's test files + Smoke.Security. On Task 5 run the full suite, E2E and the listed audits, fix by severity, and write LAUNCH-CHECKLIST.md. Prepare Task 6 but do not deploy until I say go.
