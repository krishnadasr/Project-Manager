# Week 9 decisions

reviewed: false

## Task 0
| # | What | Why | How to undo |
|---|---|---|---|
| 1 | No open comments on PR #17 / #18, so nothing to fix from review. Week 8 rows in `REMAINING-DEVELOPMENT.md` marked done (owner's edit, committed here), Week 9 rows marked done. | Plan step. | n/a |
| 2 | **Bundle:** the app `Shell` is lazy-loaded (`loadComponent` in `app.routes.ts`). Source-map analysis of `main` showed the CDK overlay (32.2 kB raw), menu (18.1 kB), dialog (10.5 kB), focus monitor/trap (11.9 kB) and the shell itself (10.1 kB) all loaded on first paint only because `Shell` was imported eagerly. Before / after: **527.5 kB raw / 138.1 kB gzip (Week 8) → 524.0 / 137.4 (with Week 9 code) → 402.6 kB raw / 109.5 kB gzip**. Target ≤125 kB gzip met; the 500 kB raw budget warning is gone. | Largest first-paint cost that the marketing site and sign-in never use. | `app.routes.ts`: `component: Shell` with an eager import. |
| 3 | Top first-paint contributors left: Angular core (≈177 kB raw), router (≈82 kB), common (≈42 kB), rxjs (21 kB), marketing route registry (≈13 kB). All needed for the first route. | Framework floor; nothing more to split cheaply. | n/a |
| 4 | UI check gaps from Week 8 done: My Day dark desktop + light 390, milestones light 390, Epic panel and bulk bar at 390. No defects found. | Plan step. | n/a |

## Task 1: QA (FR-14)
| # | What | Why | How to undo |
|---|---|---|---|
| 5 | QA lives in the **Tickets** module (tables `test_suites`, `test_cases`, `test_runs`, `test_results`), like milestones. Read = project view; write = new permission `qa.manage` (Tester, Team Lead, PM, Admin/Owner). Developers and Viewers read; Developers "comment" through the bug ticket's comments. | Failed → bug needs ticket creation in the same transaction; no cross-module call. | `QaEndpoints.cs`, `Permissions.QaManage`. |
| 6 | QA states: default workflows now have **Reopened** (To do category, after To do), **In QA** (In progress, after Ready for QA) and **Verified** (Done category, before Done). Existing projects are upgraded once at start-up (`QaStatesUpgrade`, idempotent, logs which keys it changed); custom workflows without "Ready for QA" are skipped. QA Pass → Verified (else Done); QA Fail → Reopened (else back to work). Reopened ticket picked up by an assignee moves to the in-progress status. "Done" actions use the status named Done first. | FR-14 state list; keep old workflows working. | Remove the upgrade call in `Program.cs`; statuses stay as data. |
| 7 | Week 2 tests changed: QA Fail now expects **Reopened** (was back to In progress). | Spec change for FR-14, not a weakened test. | `BlockersTests`, `TicketRulesBacklogTests`. |
| 8 | Case versioning = version number on the case + a full snapshot of the case in each result. Old runs show the version they used; no separate version table. Archive (not delete) keeps history. | Smallest model that keeps old runs stable. | `TestResult` snapshot fields. |
| 9 | Suites are flat (no nesting). Run cases picked by suites, tags, stories or ids; none = every live case. | Plan says "suites"; nesting not asked. | n/a |
| 10 | Pass rate = passed ÷ (total − skipped), 1 decimal; Not run counts in the denominator. Readiness: Not ready if a Critical/Blocker bug is open, no run exists, or pass rate < 80; At risk if a Major bug is open or pass rate < 95; else Ready. Thresholds in config `Qa:Readiness` (80 / 95). **Owner to confirm 80 / 95.** | Plan formula; "critical" = Critical + Blocker, "high" = Major. | `appsettings.json` `Qa:Readiness`. |
| 11 | Failed → bug: Bug ticket "Fails: {case}", steps + expected + actual note in the description, severity from case priority (Urgent → Critical, High → Major, else Minor), label `qa`, milestone = run's, Relates link to the case's stories, linked back to the result (once). | Plan "prefilled + linked". | `FileBug` in `QaEndpoints.cs`. |
| 12 | Result attachments upload to the project Drive (top level) and are stored as file ids on the result; reads go through Drive's own checks. | Reuses the Drive upload; no new storage path. shortcut: files land at Drive top level, move to a "QA" folder later. | `QaRun.attach`. |
| 13 | **Canvas differences** (QA boards exist on the canvas): Test cases is a filtered list + inline editor, not a table with case IDs (TC-n) and "Last result"; Test run has no "Finish run" button (a run is done when nothing is Not run); readiness is its own page linked from the milestone, not a panel under the Releases list with a "Tests passed" column. | Time; the data for "last result" and a "tests passed" column per release needs one more query each. Proposed for Week 10 polish. | n/a |

## Task 2: Notifications (FR-10)
| # | What | Why | How to undo |
|---|---|---|---|
| 14 | Events: assigned, mentioned, status changed on a watched ticket, blocked, escalated, due soon, overdue, test run assigned, QA failed, standup posted. Preferences grid (event × In app / Email now / Daily digest) in Profile → Notifications, stored per user as "Kind.Channel" keys; defaults: in-app for all, email for mentions/assigned/escalated, digest for due soon/overdue/standup. | FR-10.3 grid. | `NotificationPrefs` in `Notification.cs`. |
| 15 | One notification row per user per event (outbox message id + user), so replays never duplicate. Batching: more than 5 unread on one ticket within 10 min fold into one "N updates on KEY" (`Notifications:BatchOver`, `BatchWindowMinutes`). | Plan rules; config, not code. | `NotificationRules`. |
| 16 | Daily digest at 08:00 in the user's time zone on their working days (`Notifications:DigestHour`), hourly job, sent only if something is pending, claimed per local day so a re-run never sends twice. User time zone comes from the browser (sent once per session, default Asia/Kolkata). | Required edge case; no profile time-zone field yet. | `DigestJob`. |
| 17 | Unsubscribe links: HMAC-SHA256 signed (org, user, setting, expiry 60 days), page `/app/unsubscribe` without sign-in. Key = `Notifications:UnsubscribeKey`, else derived from the DB connection string (already secret in API and worker). **Optional owner action:** set `Notifications:UnsubscribeKey` in Key Vault. | No new secret needed to ship. | `UnsubscribeTokens`. |
| 18 | Due soon = assignee's local date is the due date or the day before; overdue = local date after due, from 08:00. One reminder per ticket + kind + due date (unique key). | Simple, idempotent under hourly runs. | `DueReminderJob`. |
| 19 | Jobs run in the worker (and in the API when `Outbox:RunInApi`). shortcut: two workers at once could double-send a digest in the same hour; single worker in beta, add a lease when scaling out. | No distributed lock in the stack. | `HourlyJobsWorker`. |

## Task 3: Blocker escalation (FR-7.2)
| # | What | Why | How to undo |
|---|---|---|---|
| 20 | Project setting "Escalate blockers after N working days" (default 2, 1–30) in Settings → General. L1 at N working days → Team Leads (else PMs); L2 at 2N → PMs. Working days and holidays from the project; clock in the project time zone. Unblock resets the level; re-block starts a new clock. **Owner to confirm default 2.** | Plan rule. | `Escalation` in `Qa.cs`, `EscalationJob`. |
| 21 | Escalated badge: ticket panel and standup show "Escalated L1/L2"; board card chip reads "Blocked Nd · L2" (solid red at L2); Pulse shows a red "Escalated" pill when any blocker is at L2. Portfolio view does not exist yet, so the red mark there comes with it. | One chip keeps the card readable at 390 px. | `project-board.html`, `pulse-strip.ts`. |

## Task 4: Async standup (FR-9.4)
| # | What | Why | How to undo |
|---|---|---|---|
| 22 | Draft built only from tickets moved to Done today, time logged today, My Day "Today" tickets/reviews/QA and my in-progress and blocked tickets. **Private to-dos are never read** (tested in `Week9AccessTests`). | Plan rule. | `StandupEndpoints.Draft`. |
| 23 | End-of-day prompt: banner on My Day after the user's standup time (default 17:30, set in Profile → Notifications) until posted; "Write today's update" button always there. Updates go to Team Leads/PMs as a digest-only notification. | Plan; canvas says 6 PM but the plan's 17:30 is newer. | `my-day.ts`, `NotificationSettings.StandupAt`. |
| 24 | **Canvas difference:** standup page writes the update in a dialog (same dialog as My Day) instead of inline above the team list; people who have not posted are listed in a side card. | One component for both entry points. | n/a |

## Other
| # | What | Why | How to undo |
|---|---|---|---|
| 25 | Commits grouped backend / frontend / docs. | Tasks share `Ticket`, `TicketsDbContext` and notifications. | n/a |
| 26 | Pre-existing flaky tests, not changed: `SprintsTests.Plan_start_and_burn_down_a_sprint` and `TimeBacklogTests.Durations_of_1_minute…` fail between 18:30 and 24:00 UTC (they use the UTC date while the project's day is Asia/Kolkata). Verified they fail the same on `main`. Added to TEST-PLAN for Milestone 3. | Not this week's code; not weakened. | n/a |
| 27 | Later: case IDs + last result column, "Finish run", nested suites, QA folder in Drive, profile time-zone field, digest lease for multiple workers, Portfolio red marker. | Outside this week's plan. | n/a |
