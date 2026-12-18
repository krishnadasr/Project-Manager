# Week 1 build plan: foundations, accounts, roles, projects, tickets
Phase 3 Develop · Thu 17 Dec to Wed 23 Dec 2026 · about 3 h/day (about 20 h)
Mode: autonomous after Task 1 · Owner review: once after Task 1 (setup), once at the end (PR)

**Goal of the week.** A working skeleton you can sign up to: create an org, invite people with roles, create a project with the designed Create project screen, edit its General / Members / Workflow settings, archive it, and create and edit tickets in the side panel. Light/dark switch works. Everything is tenant-safe.

Read first: `CLAUDE.md` (rules, stack, testing rules). Branch: `week-1` from `main`.

Testing this week (see CLAUDE.md): build + lint, the test file(s) of the area you built, and `Smoke.Security`. Nothing else.

---

## Task 1: Foundations (STOP after this for the owner's OK)
- Repo layout from CLAUDE.md; `.editorconfig`, `Directory.Build.props` (nullable, warnings as errors), Angular strict mode, ESLint.
- Docker Compose with PostgreSQL 17; EF Core 10 with one DbContext per module schema; first migration.
- Outbox: `outbox_messages` table, `IOutbox.Add()` inside the same transaction, worker host that polls and marks processed (no real handlers yet).
- Tenant: `ITenantContext` from the signed-in user, global `OrgId` query filter.
- Angular shell: routes, top bar, left nav, collapsible Pulse strip (placeholder data), mobile tab bar (My Day, Dashboard, + New ticket, Board, More).
- Tokens: light + dark CSS variables, glass variables derived from two levels (cards 60, buttons 40), inline pre-paint script, reduced-transparency forces 0.
- Shared UI: button, icon button, card, input, select, menu, dialog, side panel, toast, avatar, badge (icon set from the canvas).
- Light/dark switch in the top bar (personal, saved).
- `BRAND` constant, PWA manifest + service worker.
- GitHub Actions: build + lint + `Smoke.Security` on push. Preview deploy job prepared but off until the owner adds Azure secrets.
- Tests: tenant filter test (org A cannot read org B), outbox writes in same transaction.
- **Stop:** write `docs/week-1/SETUP-REPORT.md` (what's set up, how to run it) and wait for the owner's OK.

## Task 2: Accounts (FR-1)
- Sign up (name, email, password, org name) → verify email (dev: email written to console/`mailpit`) → sign in, sign out, forgot/reset password.
- Creating an account creates the Org with the user as **Org Owner**, plan = Free.
- Screens: SignIn, SignUp, Verify email (desktop + mobile, light + dark).
- Rate-limit sign-in and reset endpoints. Lockout after repeated failures.
- Test file: `AccountsTests.cs` + `sign-in.component.spec.ts`: sign up → verify → sign in (main); unverified user cannot sign in (edge).

## Task 3: Roles and permissions (FR-2)
- Org roles: Owner, Org Admin, Member, Guest. Project roles: PM, Team Lead, Developer, Tester, Viewer. Manager line (reports-to).
- One permission table in code (`Permissions.cs`), checked by an endpoint filter; frontend reads the same list to hide actions.
- Invite by email with role; accept invite; Free plan max 10 users (block the 11th with a clear message).
- Org members screen (Admin area) basic version.
- `Smoke.Security`: Viewer cannot edit a ticket; Guest sees only invited projects; org A user gets 404 on org B project. Main + edge for invite limit go in `RolesTests.cs`.

## Task 4: Projects (FR-3.1, 3.2, 3.3, 3.5, 3.7 partial)
- Projects list with row actions (pencil, ⋯ menu: Edit, Members, Workflow, Archive).
- Create project screen (5 sections + summary, as on the canvas); key auto-generated, unique per org.
- Project settings tabs for the beta: **General, Members, Workflow (simple status editor: add, rename, reorder, insert anywhere, map to category), Archive** (read-only, restore; delete for good = Org Owner after 30 days, button disabled until then).
- Default statuses: To do, In progress, In review, Ready for QA, Done.
- Sprints, Fields and Estimation tabs show as "Coming in January" (see Not in Week 1).
- Test file: `ProjectsTests.cs` + `projects.spec.ts`: create project (main); duplicate key rejected (edge); archived project is read-only (in Smoke.Security).

## Task 5: Tickets (FR-4)
- Create ticket (dialog + mobile Create ticket screen): type (Story, Task, Bug, Sub-task), title, description (rich text, light), status, assignee, priority, story points and hours estimate, labels.
- Bug ticket extra fields (steps, expected, actual, environment, severity) per the Bug ticket board.
- Ticket detail as **side panel by default**, "Open full page" one click away. Sub-tasks list, activity log (from outbox events).
- Ticket key `PRJ-123`, number per project, race-safe.
- Test file: `TicketsTests.cs` + `ticket-panel.spec.ts`: create + edit status (main); concurrent creates get unique numbers (edge).

## Checks and handover
- Fast checks: `dotnet build`, `npm run lint`, `ng build`, this week's test files, `Smoke.Security`.
- UI check: only this week's screens vs canvas: alignment, light/dark, 390 px.
- `docs/TEST-PLAN.md`: append the full edge-case lists for accounts, roles, projects, tickets.
- `docs/week-1/REPORT.md` (one screen), push `week-1`, open PR "Week 1: foundations, accounts, roles, projects, tickets".

## Not in Week 1
Board/list views, comments, notifications, My Day, dashboard, sprints (incl. Sprints/Fields/Estimation tabs and Edit sprint), attachments/Drive, billing, theme presets/builder, glass sliders UI, landing page.

## Owner actions this week
- Create the GitHub repo (private) and add it to Claude Code.
- Azure: subscription, resource group, PostgreSQL Flexible Server (Burstable B1ms is enough for beta), Static Web App, Container Apps environment. Add deploy secrets to GitHub by Mon 21 Dec.
- Email sending account (e.g. Azure Communication Services or Postmark) for verification emails.
- Pick 2 to 3 beta teams by 28 Dec.
- Review Task 1 setup when Claude Code stops (about 15 min).

## Prompt to start Claude Code
> Read CLAUDE.md and docs/week-1/PLAN.md. Create branch `week-1`. Do Task 1 and stop with SETUP-REPORT.md for my review. After I say OK, do Tasks 2 to 5 without stopping, following the Testing rules in CLAUDE.md (only this week's test files + Smoke.Security; no full suite). Log judgement calls in DECISIONS.md. Finish with the checks, REPORT.md, push and one PR.
