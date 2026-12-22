# Week 12 report: people, admin, workload (22 Dec 2026)

reviewed: false · Branch `week-12` · Not deployed

## Done
- **Task 0**: board filters take several values (old links still work); people search hits open the profile.
- **Task 1 FR-2.1 to 2.4, FR-1.4**: people directory, profile pages, org chart (drag or list, no loops), teams (add a whole team to a project, filter by team), org settings (logo, time zone, working days, holidays), time off, deactivate with hand-over and reactivate.
- **Task 2 FR-1.2, FR-12**: two-factor sign-in with an authenticator app, recovery codes, 30-day device, mandatory with 7 days' grace, admin reset; Admin console; append-only audit log with CSV export; workflow templates; project export (CSV, JSON) and CSV import with a check step and undo.
- **Task 3 FR-6.2 to 6.4, FR-5.2, FR-3.8**: workload view (6 weeks), over-capacity warning, assignee suggestions, hours per person in sprint planning, "require points", 4-week heatmap on the dashboard.

## Checks
| Check | Result |
|---|---|
| `dotnet build` | 0 errors, 0 warnings |
| `Smoke.Security` | 49/49 pass (5 new in `Week12AccessTests`) |
| Week 12 tests | Tickets 6/6 · Orgs 3/3 · Accounts 2/2 · Files 1/1 |
| `ng test` for the touched areas | 41/41 pass (18 files) |
| `npm run lint` / `ng build` | pass / 411.3 kB raw, **112.0 kB gzip** (+0.6 kB) |
| Migrations | All five applied to a copy of the dev database (92 orgs, 148 tickets) without errors |
| UI check | Two-factor set-up and sign-in, import, undo, export, deactivation dialog, suggestions, warning and workload run in the browser. 23 pages have no sideways overflow at 390 px. Desktop and phone looked at, **each new screen in light or dark, not every combination**. Fixed: every import column showed the same field, cut-off actions in Users and roles, uneven org chart lists, "Off" badge during two-factor set-up, settings tabs. |

The required tests follow the plan table. One difference: the product has no API tokens, so the deactivation test covers the session only (#15).

## Decisions
32 entries in `DECISIONS.md`. Please look at: existing projects keep their own calendar (#3), failed sign-ins for unknown emails aren't logged (#18), a chosen time zone no longer follows travel (#9).

## Placeholders / shortcuts
- Exports are built in memory: fine for beta sizes, stream them for very large projects.
- "Similar closed tickets" in suggestions uses the last update as the closing date.
- The QR code always uses the same mask pattern. It has not been scanned with a real phone yet.

## Needs you
- **Scan the two-factor QR code once with your phone** (Profile → Security) before anyone relies on it.
- When you deploy, take a restore point, then apply these migrations: Orgs `Week12People`, Projects `Week12People`, Tickets `Week12Workload`, Files `Week12Exports`, Notifications `Week12EmailOrg` (plus the 7 from Weeks 10 and 11 if they are still open).
- Still open: `pg_trgm` on Azure, the GitHub App and its 6 secrets, email limits, file size limit and malware scanning.
- Before Week 13: Google / Microsoft sign-in now, or after launch?
- Run `graphify update .` (new endpoints, entities and migrations).

## Test phase
13 deferred cases are in `docs/TEST-PLAN.md` under Week 12.

## Next week (13)
Insights, onboarding, theming.
