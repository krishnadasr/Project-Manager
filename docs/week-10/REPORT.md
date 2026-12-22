# Week 10 report: GitHub integration (+ email limits, date fix, QA canvas polish) (21 Dec 2026)

reviewed: false · Branch `week-10` · Not deployed

## Done
- **Task 0.1 date bug**: `TimeProvider` injected wherever "now" picks a day; the UTC fallback is gone (user's or project's zone instead). Every changed call site is listed in DECISIONS #3. `SprintsTests` / `TimeBacklogTests` now use the project's day and pass at any hour.
- **Task 0.2 email queue**: all email goes through a queue in the worker: 5/min and 10/h by default (config), Critical → Normal → Digest, digests spread over the hour, 429 pauses the queue with backoff, failed after 8 tries (kept). The admin inbox shows queue length.
- **Task 0.3 QA canvas alignments**: test case table with TC ids and last result, Finish run, Releases table with Tests passed and readiness inside it, inline standup draft.
- **Task 1 FR-15.1**: GitHub App (read-only) connected from Project settings → **Integrations**: install, callback, pick repos. PM / Org Owner / Org Admin only (server-checked). No token is stored: installation tokens are minted on demand and kept in memory.
- **Task 2 FR-15.2/15.3**: signed webhook (HMAC, replay-safe, 24 h age limit, 202 + outbox), hourly and on-connect reconciliation, key matching (this org's linked projects only). Ticket **Development** section (branches, PRs with review/build, last 10 commits, links), board PR/build chip, **Open pull requests** in release readiness.
- **Task 3 FR-15.4**: PR opened → In review, merged → Ready for QA, optional first branch → In progress. Runs as "GitHub", forward only, shows in History. On for new projects, off for existing ones.
- **Task 4 FR-15.5**: first commit, PR opened, PR merged and Verified times; Coding → Review → QA times on the ticket.

## Checks
| Check | Result |
|---|---|
| `dotnet build` api + worker | 0 errors, 0 warnings |
| `Smoke.Security` | 42/42 pass (incl. new `Week10AccessTests`; endpoint walk covers the new routes) |
| Tickets tests (Week 10 Git, date edge, QA alignments + Sprints, TimeBacklog, Milestones, Week 9 QA) | 22/22 pass |
| Notifications tests (Week 10 email queue) | 2/2 pass |
| `ng test` projects, tickets panel + development, qa, board, milestones, standup | all pass (14 in the last run, 6 earlier) |
| `npm run lint` | pass |
| `ng build` | 402.6 kB raw / 109.5 kB gzip (unchanged) |
| UI check | Integrations tab, Development section, board chip, Releases + readiness: light and dark, desktop and 390 px, no overflow. Live flow checked locally with signed sample webhooks: links, review/build badges, automatic move in History, forged signature → 401. |

Required smoke tests built exactly as in the plan table (keys main/edge, webhook security, automation main/edge, date edge).

## Decisions
28 in `DECISIONS.md`. Deliberate deviation: **GitHub App instead of OAuth app** (#15). Canvas: the Integrations board is org-level; the plan's project tab was built (#21). New screens without a canvas board: #14.

## Placeholders / shortcuts
- Email queue assumes one sender (one worker replica) (#9).
- Automation uses named statuses and skips custom workflows without them (#23).
- GitLab and Azure DevOps are "Later" cards only.

## Needs you
- **Create the GitHub App** and set the 6 secrets (`LAUNCH-CHECKLIST.md` owner action 7). Until then the tab says "Not set up on this server yet".
- Set `Email__Queue__PerMinute` / `PerHour` to your provider's limits (defaults 5 / 10).
- Apply the migrations when you deploy: Notifications `Week10EmailQueue`; Tickets `Week10QaAlignments` (backfills TC numbers) and `Week10Git`.
- Run `graphify update .` (new module files, endpoints and migrations).

## Test phase
Added "Week 10" to `docs/TEST-PLAN.md`: multiple PRs, force-push/rebase, branch deleted, uninstall / repo removed, reconciliation filling a missed webhook, token expiry, several CI apps, renamed repo, callback/webhook edge cases, email queue priority and 429 backoff, more date-line zones, visual pass.

## Next week
Per `docs/REMAINING-DEVELOPMENT.md`: Week 11 search (FR-11), views (FR-5), Drive leftovers.
