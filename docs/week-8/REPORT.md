# Week 8 report: tickets, milestones, My Day (19 Dec 2026)

reviewed: false · Branches `beta-update-2` (PR #17) and `week-8` · Not deployed

## Done
- **Task 0** (PR #17): manifest `id`, SW version bump, installed app opens `/app`; mobile header menu + sheet; lazy marketing shell (−5 kB raw); legal banner while `[PLACEHOLDER]`s remain + build warning listing them; Business 200 GB.
- **Task 1 FR-4**: Epic type + hierarchy with progress; links with automatic reverse and duplicate close; checklists (progress on cards); History tab old → new; watchers with auto-watch and "Ask to review"; bulk edit in List view (status, assignee, priority, labels, sprint, milestone; changed/skipped counts); clone and move with old-key redirect.
- **Task 2 FR-3.4**: milestones and releases (type, version tag, status, Missed computed), milestone field in panel, list, filter and bulk; milestone page with progress, overdue, open bugs; reached from More on phones.
- **Task 3 FR-9**: one ranked My Day list (assigned, reviews, QA, unread mentions, private to-dos); pins and order; Today / This week / Later with drag, menu and phone swipe; weekly reset in the user's time zone; to-dos private on the server.

## Checks
| Check | Result |
|---|---|
| `dotnet build` | 0 errors |
| `Smoke.Security` | 37/37 pass (incl. `Week8AccessTests`) |
| Tickets tests (Completeness, Milestones, MyDayPlan, Blockers) | 13/13 pass |
| `ng test` my-day, milestones, tickets, board | 16/16 pass |
| `npm run lint` | pass |
| `ng build` | initial 527.5 kB raw / 138.1 kB gzip (raw warning as before) |
| UI check | My Day (light desktop, dark 390), milestones (dark 390), Epic panel, bulk bar (applied to 2 tickets); no horizontal overflow; fixed to-do form and bulk bar layout |

## Decisions
18 in `DECISIONS.md`; #4 (Business 200 GB) needs your OK.

## New screens without canvas boards
Ticket panel checklist / links / watchers / clone / move sections, Epic children list, milestones list and detail, List view bulk bar, My Day buckets and swipe actions. Please review or add boards.

## Needs you
- Merge PR #17 and deploy it; then open the installed PWA on a phone to check it lands in the app.
- Confirm Business 200 GB.
- Run `graphify update .` (new tables and endpoints).

## Test phase
Added "Week 8" to `docs/TEST-PLAN.md`: reverse links, clone options, missed status by time zone, bucket reset across a week boundary, bulk edit of 200, move edge cases, swipe on real phones.

## Next week
Per `docs/REMAINING-DEVELOPMENT.md` (Week 9).
