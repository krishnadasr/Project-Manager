# Week 8 build plan: complete tickets, milestones and My Day
Phase 3 Develop · Starts after the Week 7 PR is merged · about 3 h/day
Mode: autonomous · Owner review: once at the end (PR)
Billing has moved to the end (owner, 19 Dec). See `REMAINING-DEVELOPMENT.md` for every remaining week.

**Goal of the week.** Tickets reach the full FR-4 feature set, projects get milestones and releases (FR-3.4), and My Day becomes the full personal planner (FR-9). We also fix the Week 7 issues before its deploy.

Read first: `CLAUDE.md`, `docs/week-7/REPORT.md` + DECISIONS, `REMAINING-DEVELOPMENT.md`, and the requirements doc FR-3.4, FR-4 and FR-9. Branch: `week-8` from `main`. The push rule already exists.

**Step 1:** check the Week 8 rows of `REMAINING-DEVELOPMENT.md` against the code. Skip anything that already exists, and log it.

Testing (owner's rule): this week's test files + `Smoke.Security` only.

---

## Task 0: Week 7 follow-ups (own small PR on `beta-update-2`, deploy before the rest)
- **PWA after the `/app` move:**
  - set manifest `start_url` and `scope` to `/app/`
  - bump the service worker version so the old cached `index.html` is dropped
  - make sure an already-installed beta PWA opens the app, not the landing page
- **Mobile header:** at 390 px the marketing header wraps to 3 rows. Replace it with a menu button and a sheet.
- **Bundle:** keep marketing, consent and GA code out of the app's initial bundle (lazy chunks), and log the before and after sizes.
- **Legal in production:** keep the "Draft, pending review" banner while any `[PLACEHOLDER]` remains in `legal.config.ts`, and add a build step that lists them.
- **Business storage:** 200 GB per org (proposed, owner to confirm). Pro stays at 50 GB and Free at 2 GB.

## Task 1: Ticket completeness (FR-4)
- **Epic type** and the hierarchy Epic > Story/Task/Bug > Sub-task. The Epic shows child progress (done / total, points).
- **Links:** relates to, duplicates, parent/child, alongside the existing blocks / blocked by. Adding a link creates the reverse link automatically. "Duplicates" offers to close the duplicate.
- **Checklists** inside a ticket: items, tick, reorder. Progress shows on board cards.
- **History tab:** every field change (who, what, when) from the existing events, with old → new values (FR-4.5).
- **Watchers:** watch/unwatch, and auto-watch on create, assign or comment (notifications come in Week 9).
- **Bulk edit** in the List view: select many, then change status, assignee, priority, labels, sprint or milestone. Each ticket is permission-checked, and the response says how many changed and how many were skipped.
- **Clone** (with or without sub-tasks and attachment links) and **move to another project**. On a move the ticket gets a new key, the old key redirects, and statuses are mapped through the target workflow's categories.

## Task 2: Milestones and releases (FR-3.4)
- A project's **Milestones** list: name, description, target date, status (planned, active, released or done, missed).
- A **release** is a milestone with type = release and an optional version tag.
- A ticket's milestone field shows in the panel, the list, filters and bulk edit.
- Milestone page: progress (tickets and points), overdue count, open bugs. The health score keeps per-project scope for now; per-milestone health is later (log it).
- Mobile: a milestone list and detail, reached from the More page.

## Task 3: My Day complete (FR-9)
- The list combines:
  - assigned tickets
  - **reviews requested** (tickets in "In review" where I'm the reviewer or a watcher with a reviewer role)
  - **mentions** not yet read
  - **private to-dos**
- **Private to-dos** (FR-9.5): only the owner sees them. No manager, admin or dashboard query can return them. Server-enforced and added to `Smoke.Security`.
- **Ranking** (FR-9.2): blocked items first, then overdue, due today, priority, then due date. The user can **pin** and **reorder**, and that order is saved per user.
- **Buckets** (FR-9.3): Today / This week / Later, by drag or the item menu. Unplanned items default by due date. The buckets reset each week in the user's time zone.
- Mobile My Day gets the same buckets with swipe actions (Done, Move to bucket).

## Required tests (this week's files)
| Case | Expected |
|---|---|
| Hierarchy (main) | Sub-task under an Epic directly → 400; Story under Epic → OK, and Epic progress updates |
| Move (edge) | Move PRJ-7 to project ABC → new key ABC-n; `/PRJ-7` redirects; a status with no match maps to that category's first status |
| Bulk edit (security) | Developer bulk-edits 5 tickets, 2 in a project where they are a Viewer → 3 changed, 2 skipped with reason |
| Private to-do (security) | Manager, Org Admin, and the dashboard and search queries cannot see another user's to-do |
| My Day ranking (main) | Pinned first, then blocked, overdue, due today, then priority |

Append the rest to `docs/TEST-PLAN.md` (Milestone 3): reverse links, clone options, milestone missed status, bucket reset across a time-zone week boundary, and bulk edit of 200 tickets.

## Checks and handover
- Fast checks + this week's test files + `Smoke.Security`.
- UI check (light and dark, 390 px): ticket panel tabs, the Epic view, milestones, bulk edit bar, My Day buckets.
- Each new screen without a canvas board follows the closest existing pattern and is listed in REPORT so it can be added to the design later.
- `docs/week-8/REPORT.md`. Push `week-8` and open the PR "Week 8: tickets, milestones, My Day".

## Not in Week 8
QA module, notification preferences, Git, search, views, people and admin, insights, onboarding, theming (Weeks 9 to 13). Billing is last.

## Owner actions
- Merge the `beta-update-2` PR and deploy, then open the installed PWA on your phone and check it lands in the app.
- Confirm Business storage (200 GB proposed).

## Prompt to start Claude Code
> Read CLAUDE.md, docs/week-8/PLAN.md, REMAINING-DEVELOPMENT.md and last week's REPORT.md/DECISIONS.md. Check the Week 8 rows against the code first and skip what exists. Do Task 0 as its own PR on `beta-update-2`, then Tasks 1 to 3 on `week-8` without stopping. Run only this week's test files + Smoke.Security. Log decisions, write REPORT.md, push and open the PRs. Do not deploy.
