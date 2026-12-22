# Week 12 build plan: people, admin, workload
Phase 3 Develop · Starts after the Week 11 PR is merged · about 3 h/day
Mode: autonomous · Owner review: once at the end (PR)

**Goal of the week:**
- Orgs can manage people properly: a people directory, teams, an org chart, profiles with capacity and time off, 2FA, deactivation with work reassignment (FR-1.2, 1.4, FR-2).
- Admins get a full console, an audit log, and CSV/JSON import and export (FR-12).
- Managers see workload against capacity, with warnings and assignment suggestions (FR-6, FR-5.2 capacity check).

**Read first:**
- `CLAUDE.md`
- `docs/week-11/REPORT.md` + DECISIONS
- `REMAINING-DEVELOPMENT.md` (Week 12 rows)
- The canvas Admin and Account pages (Users and roles, Org settings, Profile).

**Branch:** `week-12` from `main`. Add its push rule.

**Testing (owner's rule):** this week's test files + `Smoke.Security`. 2FA, deactivation and the audit log are security areas. Capacity maths is core logic, so it has the required-tests table below.

---

## Task 0: Week 11 follow-ups
- People search hits open the new people directory profile (Task 1).
- Filters: allow **multi-select** for status, assignee, label and type. The URL model takes lists, and old links still work.

## Task 1: People (FR-2.1–2.4, FR-1.4)
**People directory**
- Search, team filter and role filter. Each profile page shows avatar, title, skills, team, manager, time zone, weekly capacity, current work, and recent activity.

**Profile (FR-2.4)**
- New fields: skills (tags), weekly capacity in hours (default 40), time zone.
- These fill in the Profile placeholders from Week 2.
- **Time off:** date ranges marked full or half day. Managers see "on leave", never the reason.

**Org settings (FR-2.1)**
- Org name, logo, default time zone, working days, holiday calendar.
- Projects inherit these; their own Sprints tab can override them.

**Teams (FR-2.2)**
- Create, rename and archive teams. Add members and set a team lead.
- Add a whole team to a project in one step (FR-3.3 already allows it).
- Team filter on dashboards and the standup page.

**Org chart (FR-2.3)**
- A collapsible tree from the manager line.
- Admins can drag to change someone's manager. Cycles are blocked.
- Phones show an indented list.

**Deactivate and reassign (FR-1.4)**
- An Admin deactivates a user. The user can no longer sign in, their sessions end at once, and their history stays (names show "(deactivated)").
- A wizard reassigns their open tickets, PM roles and team-lead roles, by project.
- The last Org Owner can't be deactivated. Reactivation is possible.
- Deactivated users don't count toward the Free plan's 10 users. Billing uses this later.

## Task 2: Security and admin (FR-1.2, FR-12)
**2FA with an authenticator app (FR-1.2)**
- Use ASP.NET Core Identity's built-in authenticator support. **No new package.**
- QR code with the setup key, 10 one-time recovery codes (stored hashed), "remember this device" for 30 days, and rate-limited code entry.
- **Org Admin can make 2FA mandatory.** Users without it get 7 days of reminders, and are then blocked until they set it up.
- Admins can reset a user's 2FA, which is written to the audit log.

**Admin console (FR-12.1)**
- One Admin area with these sections: Users and roles, Teams, Org settings, Workflow templates (Org Admin edits; FR-3.5), Integrations (GitHub status), Storage usage, Email queue, Audit log, Import/Export.
- Members never see it.

**Audit log (FR-12.2)**
- Append-only. Records:
  - sign-ins: success, failure, 2FA
  - role and permission changes
  - invites
  - deactivations
  - deletions: project, file, field
  - exports
  - integration connects
  - 2FA resets
  - billing events later
- Each entry has who, what, target, IP and user agent, and time.
- Searchable and filterable, with CSV export (the export itself is logged too).
- Kept for 1 year (config).
- Only Owners and Admins can see it.

**Export and import (FR-12.3)**
- **Export:** a project to CSV (tickets, with custom fields) and JSON (everything).
  - A large export is built by the worker, with an email link that works for 24 h.
  - **CSV cells starting with `= + - @` get a leading `'`**, so the file can't run spreadsheet formulas.
- **Import from CSV:** a wizard.
  - Upload, then map columns to fields (with a saved mapping), then a dry-run preview showing errors per row, then import.
  - Max 5,000 rows per file. It creates tickets only, never overwrites.
  - Unknown assignees are left unassigned, with a warning.
  - The import can be undone for 24 h: it deletes only the tickets that import created.

## Task 3: Workload and capacity (FR-6.2–6.4, FR-5.2, FR-3.8)
**Capacity model**
- `available hours = working days in period − holidays − time off`, then × hours per day (weekly capacity ÷ working days per week), then × the project's **focus factor** (FR-3.8, default 0.8).
- Half-day leave counts as 0.5 day.

**Workload view (FR-6.2)**
- Rows = people, columns = weeks.
- Each cell shows planned hours (remaining estimates of their tickets in that week's sprint, or due that week) against available hours.
- Colours from the tokens: under 80% light, 80–100% normal, over 100% red.
- Clicking a cell drills down to the tickets (FR-8.4).
- Filter by team and project.
- Also shown as the dashboard's workload heatmap widget.

**Over-capacity warning (FR-6.4)**
- Assigning a ticket that pushes someone over 100% in the sprint or week, or to someone on leave on its due date, shows a warning with the numbers.
- It's a warning only: the assignment still goes through, and the override is logged.

**Assignment suggestion (FR-6.3)**
- The assignee picker shows up to 3 "Suggested" people. The score combines free capacity, matching skills and labels, and how many similar tickets (same labels or epic) they've closed in the last 90 days.
- Each suggestion explains why ("12 h free · skill: Angular · closed 4 similar").
- The weights sit in one config.

**Sprint capacity check (FR-5.2)**
- The Backlog's sprint header shows committed against capacity per person and in total. It warns at more than 100%, and in projects with "require points before sprint" (FR-3.8) it blocks starting the sprint.

## Required tests (values computed with code)
Smoke tests built this week:

| Case | Input | Expected |
|---|---|---|
| Capacity (main) | 2-week sprint, 10 working days, 1 holiday, 1 day leave; 40 h/week over 5 days; focus 0.8 | 8 days × 8 h × 0.8 = **51.2 h** |
| Over capacity (edge) | Same person, 60 h planned | **117.2%**, warning shown, assignment still allowed and logged |
| Deactivate (security) | Deactivated user's existing session and API token | Next request → 401; history still shows their name |
| 2FA mandatory (security) | Org makes 2FA mandatory; a user without 2FA, 8 days later | Sign-in → setup page only, no other API works |
| CSV export (security) | Ticket title `=HYPERLINK("x")` | Exported cell starts with `'` |

Append to `docs/TEST-PLAN.md` (Milestone 3):
- half-day leave
- org vs project holidays
- org chart cycle
- last Owner deactivation
- reactivation
- recovery codes used once
- remembered device expiry
- import dry run with 5,001 rows
- import undo after 24 h
- unknown assignee
- audit log retention
- suggestion weights
- capacity with no estimates

## Checks and handover
- Fast checks + this week's test files + `Smoke.Security`. Add these cases:
  - Members can't open the Admin console or the audit log.
  - Managers can't read time-off reasons.
  - Org B can't see org A's people.
- UI check (light/dark, 390 px): people directory, profile, org settings, teams, org chart, 2FA setup, Admin console, audit log, import wizard, workload view, warnings, suggestions.
- `docs/week-12/REPORT.md`. Push `week-12` and open the PR "Week 12: people, admin, workload".

## Not in Week 12
SSO / Google and Microsoft sign-in (Week 13, owner to confirm timing), Jira import (later), SCIM provisioning (later), insights/onboarding/theming (Week 13). Billing comes last.

## Owner actions
- **Deploy now, before Week 12 starts.** Weeks 9 to 11 are waiting, with 7 migrations in total (Week 10: 3, Week 11: 4). Shipping them in one big jump later is riskier than shipping now. Use BETA-UPDATE-DEPLOY Steps 1, 5 and 6, and take a DB restore point first.
- **Allow `pg_trgm`** (`azure.extensions` → `PG_TRGM`) before that deploy, so the `Week11Trigram` migration succeeds.
- Still open:
  - GitHub App + 6 secrets
  - email off the Azure-managed domain, with real queue limits
  - the file size limit and the malware-scan decision

## Prompt to start Claude Code
> Read CLAUDE.md, docs/week-12/PLAN.md, REMAINING-DEVELOPMENT.md and last week's REPORT.md/DECISIONS.md. Create branch `week-12` and add its push rule. Do Task 0, then Tasks 1 to 3 without stopping. Use Identity's built-in authenticator for 2FA (no new package), make the audit log append-only, escape CSV formulas. Build the required tests exactly as in the table. Run only this week's test files + Smoke.Security. Log decisions, write REPORT.md, push and open one PR. Do not deploy.
