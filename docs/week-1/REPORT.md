# Week 1 report (18 Dec 2026)

reviewed: false

## Done
- **Task 1 Foundations**: repo layout, PostgreSQL + EF Core (schema per module), tenant filter + write guard, outbox + worker, Angular shell (SCSS), tokens + glass, UI kit, PWA, CI. Approved by the owner.
- **Task 2 Accounts (FR-1)**: sign up (creates the Free org, you are Owner), verify email, sign in/out, forgot/reset, accept invite. Lockout, per-IP rate limits, CSRF header rule.
- **Task 3 Roles (FR-2)**: one permission table (`Permissions.cs`) checked by endpoint filters and served to the UI; invites with role; Free plan limit of 10; manager line; Users and roles screen.
- **Task 4 Projects (FR-3.1/3.2/3.3/3.5/3.7)**: list with row actions, Create project (5 sections + summary, key suggestion), settings tabs General / Members / Workflow / Archive (Sprints, Fields, Estimation show "Coming in January").
- **Task 5 Tickets (FR-4)**: create dialog + mobile page, Story/Task/Bug/Sub-task with bug fields, side panel + full page, sub-tasks, activity log from outbox events, race-safe `KEY-n` numbers.

## Checks (all pass)
`dotnet build` (0 warnings) · `Smoke.Security` 7/7 · Platform 3 · Accounts 2 · Orgs 2 · Projects 2 · Tickets 2 · `npm run lint` · `ng build` (initial 117 KB gzip, budget 250) · web specs: accounts 2, projects 2, tickets 2, theme 2.
UI check: sign-up → verify → project → ticket → status change in the browser; dark + light, desktop + 390 px. Fixes from it are in the last commit.

## Decisions
#25–#50 in `DECISIONS.md`. Worth a look: #26–27 (CSRF and same-origin deploy), #28 (Members can create projects), #34 (invites count toward the 10), #36 (project invite → Guest/Member org invite), #43 (rich text stored as sanitized HTML).

## Blockers (need the owner)
1. **`main` is not on GitHub**, so the PR can't be opened. `week-1` is pushed. Run `git push -u origin main` once, then open the PR (command in the hand-off message).
2. Cloud deploy needs Azure: same-origin `/api`, persisted data-protection keys, a real email sender (#27, #30).

## Placeholders
Pulse strip numbers, My Day / Dashboard / Board pages, "Continue with Google", org switcher, Deactivate / Reassign work, teams, comments and files, sprint field, ticket keyboard navigation. Text written by Claude is `reviewed: false`.

## For the test phase (29 Dec)
Full lists in `docs/TEST-PLAN.md` (Week 1 sections): lockout and rate limits, token expiry, invite edge cases, owner rules, workflow moves, archive/delete, transition rules per role, HTML sanitizing, 390 px + light for every account screen.

## Next week
Week 2 plan: PR follow-ups, Board and List (drag-drop), comments + mentions + notifications (SignalR), My Day with blockers and QA states, dashboard, v0.1 release.
