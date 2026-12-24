# Week 13 build plan: insights, onboarding, theming + Google/Microsoft sign-in (switched off)
Phase 3 Develop · the last feature week before Milestone 3 · Starts after the Week 12 PR is merged · about 3 h/day
Mode: autonomous · Owner review: once at the end (PR)

**Goal of the week:**
- Managers get real insights: cycle and lead time, activity feeds, Deep dive, and a dashboard they can arrange themselves (FR-7.1, 7.5, 8.1, 8.3, 8.5).
- New teams get a guided start with a sample project (FR-13.2–13.4).
- Admins get theme presets and the custom theme builder (FR-18).

This finishes every non-billing row of `REMAINING-DEVELOPMENT.md`.

**Read first:** `CLAUDE.md`, `docs/week-12/REPORT.md` + DECISIONS, `REMAINING-DEVELOPMENT.md` (Week 13 rows), and the canvas Dashboard (Deep dive, Customize), Onboarding and Theme boards. Branch: `week-13` from `main`, and add its push rule.

**Testing (owner's rule):** this week's test files + `Smoke.Security`. The metric maths and the contrast check are core logic, so they get the required-tests table below.

---

## Task 0: Week 12 follow-ups
- **2FA QR code:**
  - Check the self-built QR against a reference decoder in a test, so the encoded `otpauth://` URI round-trips.
  - Always show the manual setup key next to it.
  - If it can't be verified, log it and ask before adding a QR package.
- **Failed sign-ins for unknown emails (#18):**
  - Keep them out of the org audit log, which is correct, because the attempt belongs to no org.
  - Write them to a **platform security log** (App Insights) with the IP and a hashed email, and alert on bursts. That way credential-stuffing is visible.
- **Exports:** stream large CSV/JSON exports instead of building them in memory, if it's a small change. Otherwise log it for Milestone 3.

## Task 1: Insights (FR-7.1, 7.5, 8.1, 8.3, 8.5, 15.5)
- **Time in status** for every ticket, from status history (FR-7.1):
  - **Lead time** = created → first Done or Verified.
  - **Cycle time** = first In progress → first Done or Verified.
  - Both are shown in days with one decimal, using calendar time. Working-time can come later; log it.
  - Git stages (Coding → Review → QA) come from the Week 10 timestamps.
- **Widgets (FR-8.3):**
  - **Cycle-time trend:** median and P85 per week, with a scatter of tickets.
  - **Upcoming milestones:** the next 4, with progress and risk.
  - Lead-time distribution.
  - Percentiles use the **nearest-rank** method, the same in every chart.
- **Deep dive (FR-8.1):**
  - Pick a metric, then group by project, team, person, type or label, with date range filters.
  - Every number drills down to the filtered ticket list (FR-8.4).
  - CSV export of the table, using the formula escaping from Week 12.
- **Customize (FR-8.5):**
  - Add, remove, resize and reorder widgets per dashboard scope (desktop, CDK drag-drop). Save the layout per user, with Reset to default.
  - Phones show a fixed single column in the saved order.
- **Activity feeds (FR-7.5):** per project, per person (profile page) and per ticket (exists). They come from the existing events, are filtered by permission, and are paged.
- **Performance:** heavy numbers come from pre-computed daily tables filled by the worker (requirements: "read-heavy dashboard numbers from pre-computed tables"). Each widget must load in under 300 ms on beta-sized data.

## Task 2: Onboarding (FR-13.2–13.4)
- **Wizard after sign-up** (canvas Onboarding board):
  1. Name the org (time zone, working days).
  2. Invite teammates.
  3. Pick a template: Scrum, Kanban, Bug tracking or Generic.
  4. Optionally import a CSV (Week 12 wizard).
  5. Finish on My Day.
- Every step can be skipped and resumed from a "Getting started" checklist card.
- **Sample project (FR-13.3)** with demo data:
  - 1 sprint, about 30 tickets, a few blocked and reopened, test runs, time entries.
  - Results: the Super Dashboard and health score work on day one.
  - It is clearly marked "Sample". One click deletes it completely.
  - Sample data never counts toward plan limits, and it is excluded from org analytics.
- **Activation events (FR-13.4):** sent to product analytics only with consent; in-app they are first-party and anonymous per org. Events:
  - `signup_completed`
  - `org_named`
  - `invite_sent`
  - `first_project_created`
  - `first_ticket_created`
  - `first_teammate_joined`
  - `sample_deleted`

  Also an Admin-only "Activation funnel" view for you, the platform owner, behind a platform-admin role. It is not visible to customer orgs.

## Task 3: Theming (FR-18)
- **5 presets**, alongside built-in light and dark. Midnight Navy + Warm Sand stays the default. Each preset has light and dark variants.
- **Custom theme builder:**
  - Colours per mode, logo, corner style, font from a short self-hosted list, and a live preview.
  - Org default glass levels for cards and buttons (FR-18.2). Users' personal overrides still win.
  - A **WCAG AA contrast check blocks saving**: 4.5:1 for text, 3:1 for large text and UI parts. The checker names the failing pair and suggests the nearest passing shade.
- Only the Org Owner and Org Admin can edit. The **custom brand theme is a Business-plan feature**: gate it with the entitlement check now, and leave it unlocked for everyone until billing ships (log it).
- All of it stays on the existing tokens and CSS variables, set before first paint, so the page doesn't flash.

## Task 4: Google and Microsoft sign-in, built but switched off (FR-13.1, FR-1.5)
Owner decision, 24 Dec: **build now, switch on later**.
- External logins through ASP.NET Core Identity's Google and Microsoft account handlers.
  - Ask before adding any package; the Google and Microsoft handlers are separate packages.
  - Sign-up creates the org as today.
  - An existing email + password account is linked only after the user signs in with the password once. Never auto-merge by email.
  - Org-mandatory 2FA still applies.
- **Behind a config flag, off by default.** The Google consent screen needs the app name, home page and privacy-policy URL on a real domain, so it is switched on when the brand and domain exist.
- While the flag is off, no buttons show and the external-login endpoints answer 404.

## Required tests (values computed with code)
Smoke tests built this week:

| Case | Input | Expected |
|---|---|---|
| Cycle time (main) | 7 tickets with cycle times 1, 2, 2, 3, 5, 8, 13 days | median **3.0**, P85 (nearest-rank) **8.0** |
| Lead vs cycle (edge) | Ticket created Mon 09:00, In progress Wed 09:00, Done Thu 21:00 | lead **3.5** days, cycle **1.5** days |
| Contrast (main) | Text `#1B2F5C` on `#FAF6EF` | **12.12:1**, save allowed |
| Contrast (edge) | Text `#C9A36B` (sand) on `#FAF6EF` | **2.18:1**, save blocked with a suggestion |
| Sample project (edge) | Free org with 9 users and the sample project | Sample isn't counted; 10th real user allowed; deleting the sample removes all its rows |
| External login (security) | Google login with the email of an existing password account | Not merged and not signed in; asks for the password once before linking |
| External login (flag off) | Call the external-login endpoints | 404, and no buttons on sign-in or sign-up |
| Activity feed (security) | User without access to project WEB | WEB events never appear in any feed |

Append to `docs/TEST-PLAN.md` (Milestone 3):
- reopened tickets in cycle time (first Done only)
- tickets never started
- time-zone week buckets
- widget layout after a new widget ships
- wizard resume
- sample deletion during an active sprint
- preset switch with user glass override
- builder font loading and CLS
- dark contrast `#9DB8E6` on `#0A0A0B` (9.83:1)
- external login: org-mandatory 2FA still applies, unlinking, and a provider account with no verified email

## Checks and handover
- Fast checks + this week's test files + `Smoke.Security`.
  - Add a check that members can't edit the theme.
  - Add a check that customer orgs can't open the platform activation funnel.
- UI check (both light and dark, 390 px): insights widgets, Deep dive, customize mode, activity feeds, onboarding wizard, sample banner, presets, theme builder, contrast errors.
- `docs/week-13/REPORT.md`. Push `week-13` and open the PR "Week 13: insights, onboarding, theming".
- **After this week:** run `REMAINING-DEVELOPMENT.md` check. Every non-billing row must be done, partial (with a reason), or moved to "after launch" with your OK. Then comes **Milestone 3, the full test pass**.

## Not in Week 13
AI insights, working-time cycle metrics, weekly timesheet reports (Phase 2 per the requirements doc), GitLab and Azure DevOps, SCIM and enterprise SSO. Billing comes after Milestone 3.

## Owner actions
- **Google/Microsoft sign-in is decided:** built now, switched on later. It needs the brand and domain first, then a Google and a Microsoft app registration with their secrets.
- **Deploy before this week.** The reports show Weeks 9 to 12 as not deployed. That is up to 15 migrations (Week 9: 3, Week 10: 3, Week 11: 4, Week 12: 5), fewer if some weeks are already live. Check the running revision first. The risk grows with every week.
  1. Allow `pg_trgm`.
  2. Take a restore point.
  3. Deploy using BETA-UPDATE-DEPLOY Steps 1, 5 and 6.
  4. Then scan the 2FA QR code with your phone, and also test with a second authenticator app.
- Still open: GitHub App secrets, email off the Azure-managed domain, file size limit and malware scanning.

## Prompt to start Claude Code
> Read CLAUDE.md, docs/week-13/PLAN.md, REMAINING-DEVELOPMENT.md and last week's REPORT.md/DECISIONS.md. Create branch `week-13` and add its push rule. Do Task 0, then Tasks 1 to 4 without stopping. Task 4 is built behind a config flag that stays off. Use nearest-rank percentiles and the contrast rules exactly as written. Build the required tests as in the table. Ask before any new package. Run only this week's test files + Smoke.Security. Log decisions, write REPORT.md, push and open one PR. Do not deploy.
