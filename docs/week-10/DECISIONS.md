# Week 10 decisions

reviewed: false

## Task 0.1: the UTC-date bug (TimeProvider)
| # | What | Why | How to undo |
|---|---|---|---|
| 1 | Root cause: the product already used the project's zone in most places. The bug was (a) a **UTC fallback** in `WorkEndpoints.Today()` when the browser sent no date (milestone list, team standup page without `day`, API clients), and (b) the two tests building "today" with `DateTime.UtcNow`. Between 18:30 and 24:00 UTC the UTC date is a day behind Asia/Kolkata. | Plan Task 0.1. | Revert `65c3255`. |
| 2 | `TimeProvider` is injected everywhere "now" decides a day (`TryAddSingleton(TimeProvider.System)` in Platform). New helper `Platform.Dates`: `DateIn(now, tz)`, `TimeProvider.TodayIn(tz)`, `TimeProvider.Today(browserDate, tz)` (a browser date is accepted only within ±1 day of UTC, else today in the zone). Tests pin the clock with `TestClock` (`app.Clock.Now`). | One rule in one place; fake clock in tests. | Delete `Dates.cs`, inline `DateTimeOffset.UtcNow`. |
| 3 | **Changed call sites** (every one): `Project.TodayIn` (now via `Dates.DateIn`); `ProjectsService` ctor takes `TimeProvider`, `SprintRules.Today` set from `time.TodayIn(p.TimeZone)` (was computed from the system clock); `WorkEndpoints.TodayAsync` replaces `Today()`: fallback = the user's zone (`IUserClock`) instead of UTC, used by `/my-day`, `/my-day/plan`, `/pulse`, `/dashboard`; `MilestoneEndpoints` List and Get: `time.Today(today, project zone)`; `StandupEndpoints` Draft and Post: `WorkEndpoints.TodayAsync`, Team: default day = project's `SprintRules.Today`; `HourlyJobsWorker` passes `time.GetUtcNow()` to jobs. Tests: `SprintsTests`, `TimeBacklogTests` use `app.Clock.TodayIn("Asia/Kolkata")`. | Plan asks for the list. | Revert per file. |
| 4 | New `Week10DateEdgeTests` (theory 19:00 and 23:59 UTC, project in Asia/Kolkata): sprint day 1 = the IST date (next calendar day), burndown, time log on the IST day accepted / two days ahead rejected, standup default day = IST date. | Required smoke row "Date bug (edge)". | n/a |

## Task 0.2: email queue
| # | What | Why | How to undo |
|---|---|---|---|
| 5 | Every email goes into a table `notifications.email_queue`; `EmailQueueSender` (worker, or API when `Outbox:RunInApi`) sends it. The real transport (SMTP / log) is a keyed service `email-transport`; `IEmailSender` is now the queue. | Rate limits and retries need one place that owns sending. | `NotificationsModule`: register the transport as `IEmailSender` again. |
| 6 | Limits from config `Email:Queue` (defaults **5 / minute, 10 / hour**, 8 attempts, poll 10 s). Order: **Critical** (verify, reset, invite, waitlist confirm) → **Normal** (mentions, assignments, other events) → **Digest**. Digests get a random 0–59 min start so they spread over the hour. | Plan rule; Free provider tiers. | `appsettings.json` `Email:Queue`. |
| 7 | 429 / throttling (`EmailThrottledException`, SMTP 421/450/451/452) pauses the **whole queue** with backoff 1, 2, 4 … 60 min; other errors back off only that email. After 8 attempts the row is **Failed** (kept, never dropped silently). Sent rows: body cleared at once, row deleted after 7 days. | "Nothing dropped silently"; less personal data at rest. | `EmailQueue.cs`. |
| 8 | Admin (operator) inbox shows queue length: waiting, failed, sent last hour, oldest waiting. | Plan "admin sees queue length". | `inbox.ts` section. |
| 9 | shortcut: one sender instance assumed (the worker). Two workers could double the rate; fine at max 1 replica. Upgrade: row lock (`FOR UPDATE SKIP LOCKED`) when the worker scales out. | $0 hosting runs one replica. | n/a |

## Task 0.3: QA canvas alignments (Week 9 #13, #24)
| # | What | Why | How to undo |
|---|---|---|---|
| 10 | Test cases: table with **TC-n** id (per project, backfilled by creation order), title, linked story, priority, **last result** (from the newest run that has the case); editor beside the table. | Canvas TestCases board. | Revert `92e2590`. |
| 11 | Test run: **Finish run** button (QA manage); a finished run is read-only (results → 409). | Canvas TestRun board. | `FinishRun` in `QaEndpoints`. |
| 12 | Releases: table with **Tests passed** column (pass rate of the release's newest run) and readiness **inside Releases** (embedded panel), plus a small "done/total tickets" under progress. `milestones.spec.ts` assertions changed to the table cells: layout change from the canvas, not a weaker test. | Canvas Releases board. | `milestones.ts`. |
| 13 | Standup: today's draft is **inline** on the standup page (same component as the dialog), the "Write my update" button is gone. | Canvas Standup board. | `standup.ts`. |
| 14 | **New screens without a canvas board:** ticket panel **Development** section, project settings **Integrations** tab (the canvas Integrations board is org-level, see #21), board card PR/build chip, readiness "Open pull requests" card. Built from existing card/badge patterns. | Plan asks for the list. | n/a |

## Tasks 1–4: GitHub (FR-15)
| # | What | Why | How to undo |
|---|---|---|---|
| 15 | **GitHub App, not OAuth app** (deliberate deviation from FR-15.1 wording). Read-only permissions: Metadata, Contents, Pull requests, Checks, Commit statuses. Events: push, create, delete, pull_request, pull_request_review, check_suite, check_run, status, installation, installation_repositories. | Per-repo install, short-lived tokens, no user token to keep. | n/a |
| 16 | **No token is stored.** Installation tokens are minted on demand with an RS256 app JWT (built-in `RSA`, plain `HttpClient`, no Octokit) and kept in `IMemoryCache` until 5 min before expiry. The install callback's OAuth code is exchanged once to check the GitHub user really has that installation, then dropped. | User rule; stack rule 2 (no new package). | `GitHubProvider.cs`. |
| 17 | Git lives in the **Tickets** module (tables `git_*`): linking and automation change tickets in the same transaction, like QA. `IGitProvider` keeps GitHub behind one interface; **GitLab and Azure DevOps later**. | No cross-module writes. | n/a |
| 18 | An installation belongs to **one org** (unique installation id; a second org gets "already used by another organization"). One repo can link to several projects in the same org. Connect, repo link/unlink and rules = `project.settings.edit` (PM, Org Owner, Org Admin), checked on the server. | Plan; prevents cross-org data. | `GitEndpoints.cs`. |
| 19 | Webhook `POST /api/integrations/github/webhook`: body ≤ 5 MB, HMAC-SHA256 checked with `FixedTimeEquals` (401), delivery id stored (replay → 202, no second processing), deliveries older than **24 h** (PR/review/check time) → 400, then stored and handed to the outbox, 202. Unknown installations are acknowledged and dropped. Push events are not age-checked (a push may carry old commits). Exempt from the `X-Requested-With` CSRF check (GitHub calls it; the signature is the check). | Plan security rules. | `Program.cs` exemption line. |
| 20 | Keys: `(?<![A-Za-z0-9])KEY-n(?![A-Za-z0-9])`, case-insensitive, only keys of projects in the **same org linked to that repo**; unknown keys and missing tickets ignored. Branch name + commit message + PR title/body + PR head branch. A commit also links via the branch it was pushed to. | Plan + smoke table. | `GitKeys.cs`. |
| 21 | Canvas has an **org-level** Integrations board (GitHub, GitLab, Azure DevOps, Slack, Teams, Webhooks); the plan asks for a **project** settings tab. Built the project tab (GitHub active, GitLab / Azure DevOps "Later"); org-level admin page with Slack/Teams/Webhooks stays for Week 12 Admin. | Plan wins for the flow; canvas cards reused. | n/a |
| 22 | Automation: rules row per project. **New projects: PR rules on** (via `ProjectCreated`); **existing projects: no row = all off**. Moves only forward by board position, never out of a Done-category status, as actor **"GitHub"** (History + watcher notifications). Merged = every linked PR merged or closed and at least one merged. Draft PRs never move to In review. | Plan Task 3. | `GitSync.AutomateAsync`. |
| 23 | shortcut: automation uses the workflow's named statuses ("In review", "Ready for QA", back-to-work status) and skips if a custom workflow lacks them; it does not run per-role transition checks (system actor). Upgrade if custom workflows get transition rules. | No transition rules exist yet. | n/a |
| 24 | Cycle stamps on the ticket: first commit, PR opened, PR merged, **Verified** (first move to a status named Verified, stamped by the activity writer). Ticket shows Coding (first commit → PR opened), Review (→ merged), QA (→ Verified). Trend charts are Week 13. | Plan Task 4. | `Ticket` fields + `ActivityWriter`. |
| 25 | Reconciliation: hourly over every repo still linked to a project, and once on connect: the 30 most recently updated PRs (last 14 days), reviews and checks of up to 10 open ones, up to 100 branches, commits of the last 7 days (50 max). One failing repo doesn't stop the others. | Webhooks can be missed (scale to zero, GitHub outage). | `GitReconcileJob`. |
| 26 | Unlinking a repo hides its data on that project's tickets (Development filters to linked repos); data goes when the app is uninstalled or the repo removed from the installation. | Re-linking shows history again. | `UnlinkRepo`. |
| 27 | Board: chip "PR / Draft / Merged" coloured by the open PRs' build (green passed, red failed, amber running). Readiness: "Open pull requests" card. List view unchanged. | Plan "small PR/build indicator". | `project-board.html`. |
| 28 | Endpoint walk (Smoke.Security) seeds a linked repo so new routes are walked; `GET …/integrations/github/available` is a manager-only read (it asks GitHub), listed as such in the walk. | New routes must be walked; not a weaker test. | `EndpointWalkTests.ManagerOnlyReads`. |

## Later
- GitLab, Azure DevOps providers (`IGitProvider`).
- Writing back to GitHub (comments, status checks).
- Org-level Integrations admin page (canvas board) with Slack / Teams / Webhooks: Week 12.
- Cycle-time trend charts: Week 13.
