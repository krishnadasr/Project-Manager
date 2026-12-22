# Week 12 decisions

reviewed: false

## Task 0: Week 11 follow-ups
| # | What | Why | How to undo |
|---|---|---|---|
| 1 | Status, assignee, type and label filters take **several values** (`status=a&status=b`). Old single-value links still work, and saved views and the CSV export read the same keys. | Week 11 #12 left them single-select. | `ticket-filter.ts`, `TicketFilter.cs`. |
| 2 | A people hit in search opens `/app/people/{id}`. | Week 11 #11. | n/a |

## Task 1: People, teams, org settings (FR-2, FR-1.4)
| # | What | Why | How to undo |
|---|---|---|---|
| 3 | Defaults for existing orgs: Asia/Kolkata, Mon to Fri, no holidays, 40 h a week, focus factor 0.8. **Existing projects do not inherit the org calendar** until a PM turns it on; new projects do. | An update must not change running burndowns. | Migrations `Week12People`. |
| 4 | Inheritance **copies** the calendar to the project through an outbox event. The project's time zone follows only if it equals the old org default. | No cross-module reads; a zone somebody picked stays. | `OrgSync` in `PeopleSync.cs` (Projects). |
| 5 | The org logo is stored in the database (max 256 KB; PNG, JPEG or WebP, checked by the file's first bytes) and shown in the sidebar. Holidays are dates without names. | Small, no blob storage set-up needed. | `OrgLogo` (Orgs). |
| 6 | **Deactivation:** the admin picks one "hand over to" person per project; everything is checked before anything changes. The only PM of a project needs a successor (400 otherwise). It can be repeated and reversed. PM and Team Lead roles go to that person; an org team they led is left **without a lead** until an admin picks one. | Half-done hand-overs lose work. | `WorkloadEndpoints.cs` (Tickets). |
| 7 | An old invite can't undo a deactivation. Adding a deactivated person's email to a project is refused. | Otherwise a deactivated person could get back in. | `OrgsService.cs`, `ProjectEndpoints.cs`. |
| 8 | "Current work" and "recent activity" show only projects the viewer can see. Activity from before this week has no actor id, so it does not appear under "recent". | Tenancy and project privacy. | `ActorUserId` on activity. |
| 9 | A chosen time zone in the profile wins. The browser's zone only fills an empty setting; it no longer follows travel. | A picked setting must not change by itself. | `NotificationEndpoints.cs` (`auto`). |
| 10 | The sidebar "Settings" placeholder became **People** and **Admin console**. `/app/settings` goes to the profile. Members without admin rights are sent from `/app/admin` to People. | Two real destinations instead of one empty page. | `shell.html`, `admin.routes.ts`. |
| 11 | Workflow templates change **new** projects only. `QaStatesUpgrade` still adds In QA / Verified / Reopened to a custom template that keeps "Ready for QA". | Existing boards must not move. The QA flow needs those states. | `WorkflowTemplateEndpoints.cs`. |

## Task 2: Security, admin, export and import (FR-1.2, FR-12)
| # | What | Why | How to undo |
|---|---|---|---|
| 12 | **2FA uses Identity's authenticator** (no new package). Set-up needs no password; turning it off, new recovery codes and a password change do. Identity keeps the authenticator key readable in the database; recovery codes are hashed. | Owner instruction. The key must be readable to check a code. | n/a |
| 13 | The **QR code is drawn by about 100 lines of our own TypeScript** (`shared/qr.ts`), so the key never leaves the browser. It was compared with `qrcode-terminal` for every length from 1 to 271 with no differences; one result is pinned in the spec. | No new dependency without the owner's OK. | Swap in a library. |
| 14 | Mandatory 2FA gives a **7-day grace period** with a banner. After that every API except set-up answers 403, and the app opens the set-up page. | Plan. | Turn it off in Organization settings. |
| 15 | There are **no API tokens** in the product, only the session cookie. The required test "session and API token → 401" therefore proves the session only. | Nothing to revoke. | Extend the test when tokens exist. |
| 16 | The **audit log is append-only in the database**: triggers refuse UPDATE, DELETE and TRUNCATE. Only the retention job can delete, and only entries older than 30 days. Default retention is 365 days (`Audit:RetentionDays`, never under 30). | Owner instruction; app code alone can't guarantee it. A database superuser could still remove the trigger. | Migration `Week12People` (Orgs). |
| 17 | The log stores ids and looks up names when read ("Deleted user" after an account is erased). | Erasure requests must work without editing the log. | `AuditLog.cs`. |
| 18 | Failed sign-ins for an **unknown email** are not recorded. | They belong to no org. | n/a |
| 19 | The email queue page shows only mail sent for this org, not sign-up or password-reset mail. | Those belong to a person, not the org. | `OrgId` on the queue. |
| 20 | Exports are built by the background worker, one at a time per format, kept 24 hours. The email links to the app page; the download needs a sign-in and gives a 5-minute link. | An emailed file link could be forwarded. | `ExportEndpoints.cs`, `ExportBuilder.cs`. |
| 21 | Every CSV (tickets, audit log, project export, problem rows) puts `'` before cells that start with `= + - @`, tab or CR. The filtered ticket CSV is now audited too. | Formula injection. | `Csv.Cell` (platform). |
| 22 | Import: Jira sub-tasks become Tasks; unknown types, statuses and assignees fall back with a note; ambiguous dates are row errors; nobody is notified. **Undo deletes only that import's tickets**, within 24 hours. | Safe by default. | `ImportEndpoints.cs`, `TicketImport.cs`. |
| 23 | Import and export live on the project settings tab "Data"; the Admin console links there. | They need project permissions. | n/a |
| 24 | Deleting a project now also removes its saved views, imports and Git links. | They were left behind. | `DeleteProjectTickets` (Tickets). |

## Task 3: Workload (FR-6.2 to 6.4, FR-5.2, FR-3.8)
| # | What | Why | How to undo |
|---|---|---|---|
| 25 | Sprint tickets are spread evenly over the sprint's remaining working days; others count in their due week; overdue work counts now. **Past days count as zero.** Tickets without hours count as 0 and are shown as "2 ?". | Simple rule people can check by hand. | `WorkloadQueries.cs`. |
| 26 | With several projects the org calendar and 0.8 are used; with one project, its own calendar and focus factor. | A person has one week, not one per project. | `WorkloadQueries.cs`. |
| 27 | People see themselves, their reports, and members of projects where they may assign anyone. Leave dates are shown to them, **never the reason**. | Plan. | n/a |
| 28 | The over-capacity warning **never blocks**; assigning anyway is logged in History as "Over capacity". | Plan. | `assignee-select.ts`. |
| 29 | Suggestions are a "Suggested" group inside the normal assignee list, each with a reason. Weights are in the config section `Suggestions`. | No new control to learn. | `assignee-select.ts`. |
| 30 | "Require points" ignores sub-tasks and epics. | They are normally not estimated. | `SprintEndpoints.cs`. |
| 31 | The team filter is a `teamId` on the dashboard, standup and workload. The board has no team filter; use several assignees. | One meaning everywhere. | n/a |

## Interface
| # | What | Why | How to undo |
|---|---|---|---|
| 32 | Row actions in Users and roles are a "…" menu, and the email sits under the name. | In the Admin console the table is narrower and the buttons were cut off. | `members.ts`. |
