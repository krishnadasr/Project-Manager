# Week 6: Milestone 2 full test pass (clear the deferred-test backlog)
Phase 4 Test (milestone pass) · Starts after the Week 5 PR is merged and deployed · about 3 h/day
Mode: autonomous · Owner review: the PR, and the beta update at the end

**Why now.** Weeks 3 to 5 (sprints, files and Drive, health score, custom fields, time) are live with beta users, but their edge cases sit untested in `docs/TEST-PLAN.md`. The owner's rule is to run full testing at a milestone, and this is that milestone. Landing and legal pages move to Week 7, and billing to Week 8. That is still well ahead of the late-February launch.

Read first: `CLAUDE.md`, `docs/TEST-PLAN.md` (all weeks), `docs/BETA-CHECKS-REPORT.md`, Week 5 `DECISIONS.md`. Branch: `m2-test` from `main`. Add its push rule.

**No new features this week.** Fix bugs only. Anything that is not a bug goes in DECISIONS as "later".

---

## Task 1: Full suites (cheapest failures first)
- Build, lint, `ng build` with budget, then `dotnet test` (all projects) and `ng test` (all specs).
- Fix what fails. Re-run only what the fixes touched, then run the full suite once more at the end.

## Task 2: Build the deferred tests from TEST-PLAN.md (Weeks 1 to 5)
Work through them in this order, by risk:
1. **Security and tenancy.** Every endpoint added in Weeks 3 to 5 (sprints, files, Drive, health, custom fields, time, dashboard scopes) must return 404 for org B, and the right 403 for each role. Write it as one table-driven test that walks the endpoint list, so new endpoints can't be missed.
2. **Money-like and data-loss logic.**
   - Storage quota: 25 MB ± 1 byte, plan quotas, thumbnails not counted.
   - File links: 2 → 1 → 0 links → trash → 30-day purge.
   - Unconfirmed-upload cleanup.
   - Custom-field delete and restore.
   - Project delete cascade (#17).
3. **Date and number logic.**
   - Sprint dates: 2 weeks, custom min/max, 2 and 43 days rejected, holidays.
   - Burndown/burn-up across a time-zone day boundary.
   - Health score: 100, "not enough data", 0 verified, slip exactly 10, band edges 80/79 and 60/59, hours mode.
   - Time durations: "1.5" = 90 min; timer limits of 1 min and 24 h.
4. **Rules.**
   - One active sprint.
   - Carry-over.
   - Free plan: 4th custom field → 402.
   - Required fields.
   - Only one running timer (a second gets 409).
   - Assets folder cannot be renamed.
   - Workflow moves per role.
   - Invite limit of 10.
   - Lockout and token expiry.
5. Everything else left in TEST-PLAN.md.

Mark each case in TEST-PLAN.md as **built** or **dropped (why)**. The backlog should end at zero open items.

## Task 3: E2E for the new flows (Playwright, Chromium + WebKit + Firefox)
- Plan a sprint: create it → drag tickets in → start → move tickets → complete with carry-over → burndown shows.
- Files: attach an image to a ticket → thumbnail appears → it shows in Assets with "Used in" → remove the link → the file stays → delete from Drive asks for confirmation.
- Health: block a ticket and push its date back → the score drops, with the reason line.
- Custom field: add one → it is required on create → filter the board by it.
- Time: start the timer → reload → stop → the entry shows on the Timesheet.
- Run these against local Docker with Azurite, not production.

## Task 4: Audits on screens added since Milestone 1
Screens: Backlog, Edit sprint, Sprints/Estimation/Fields tabs, Drive, ticket attachments, health card, My team/My reports, Timesheet.
- axe (light + dark, desktop + 390 px): 0 serious issues.
- Lighthouse mobile: Performance ≥ 85, Accessibility ≥ 95.
- Bundle budget: still under 250 KB initial.
- **Memory:** upload a 40 MP image while 2 other requests run, inside a container limited to 0.5 GiB. If it runs out of memory, lower the thumbnail limit (DECISIONS #23) to 24 MP and log it.

## Task 5: Fix by severity and hand over
- **Blocks beta:** data leak, data loss, crash, wrong numbers on the health score or quota.
- **Should fix:** broken layout or a serious a11y issue.
- **Later:** everything else, to the TEST-PLAN "Milestone 3" list.
- Write `docs/m2/REPORT.md` with: suite counts, backlog built/dropped counts, fixes, and what still needs the owner (live checks after deploy).
- Push `m2-test` and open one PR.

## Owner actions
- Merge PR #11 first, then the Week 5 PR. Deploy (BETA-UPDATE-DEPLOY.md Steps 1, 5 and 6).
- Do the signed-in live checks by hand (see the reply in chat).
- After the M2 PR: merge, deploy, and tell the beta teams what's new (health score, custom fields, time).

## Prompt to start Claude Code
> Read CLAUDE.md, docs/MILESTONE-2-PLAN.md and docs/TEST-PLAN.md. Create branch `m2-test` and add its push rule. This is the Milestone 2 full test pass: no new features. Do Tasks 1 to 5 without stopping, build every deferred TEST-PLAN case or mark it dropped with a reason, run the full suites and E2E locally, fix by severity, write docs/m2/REPORT.md, push and open one PR. Do not deploy.
