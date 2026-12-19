# Week 8 decisions

reviewed: false

## Task 0 (PR #17, branch `beta-update-2`)
| # | What | Why | How to undo |
|---|---|---|---|
| 1 | Manifest `start_url`/`scope` were already `/app/`; added `"id": "/"` and bumped the service worker `appData.version`. Home (`/`) redirects to `/app` when opened as an installed app (`display-mode: standalone`). | Installed PWAs from before the `/app` move keep their identity and open the app, not the landing page. | Remove `id` from `manifest.webmanifest` and the redirect in `home.ts`. |
| 2 | Marketing `Site` shell is lazy-loaded. Initial 526.95 kB → 521.78 kB raw (137.90 → 136.85 kB gzip). ~13 kB of marketing code stays initial (title strategy, page registry). Raw size still over the 500 kB **warning**. | Cheapest split that keeps prerender and titles working. | `marketing.routes.ts`: import `Site` eagerly again. |
| 3 | Legal draft banner now also shows while any `[PLACEHOLDER]` remains; the SEO build step **warns** with the list instead of failing. | Failing would block every build until the owner fills legal values. | `LEGAL_PLACEHOLDERS` in `legal.config.ts`; make `seo.mts` exit 1 to enforce. |
| 4 | **Confirm.** Business storage 200 GB (proposed in the plan), in `Plans.cs` and `pricing.ts`. | Plan figure; owner to confirm before launch. | Change both values. |

## Week 8 (branch `week-8`)
| # | What | Why | How to undo |
|---|---|---|---|
| 5 | Parent/child link = the existing `ParentId`; hierarchy Epic → Story/Task/Bug → Sub-task enforced on create and edit. Epic progress counts direct children (tickets and points). | One source of truth, no second parent table. | `TicketHierarchy` in `TicketExtras.cs`. |
| 6 | Links are stored twice (A blocks B and B blocked-by A). "Duplicates" offers to close this ticket to the first Done status. | Simple reads per ticket; reverse is automatic. | `TicketWorkEndpoints` links section. |
| 7 | Milestones live in the Tickets module; reading needs project view, writing needs `sprint.manage`. **Missed** is computed (target date passed while Planned/Active), never saved. | Milestones only group tickets; same rule as sprints. | `MilestoneEndpoints.cs`. |
| 8 | "Review requested" = a watcher row with a `Reviewer` flag on a ticket In review; "Reviewed" clears the flag. Auto-watch on create, assign and comment. | No new review entity. | `TicketWatcher.Reviewer`. |
| 9 | Unread mentions reach My Day through a platform interface `IUnreadMentions` (Notifications implements it). | Tickets can't reference Notifications (module rule). | Remove the interface; mentions leave My Day. |
| 10 | My Day keeps the old sections in the API (`blocked`, `due`, …) next to the new `items`. | Pulse and Dashboard still use them; no break. | Drop them once nothing reads them. |
| 11 | Ranking: pinned (own order) → blocked → overdue → due today → priority → due date → title. Pin order applies only among pinned items. Default bucket: reviews, QA, mentions, blocked, due today or late → Today; due this week → This week; else Later. A chosen bucket lasts until Monday in the user's time zone. | Plan rules; smallest data (one row per user + item). | `MyDayPlanner.cs`. |
| 12 | Phone swipe actions use CSS scroll-snap (swipe left reveals Done + Move to the next bucket); drag is off on phones, the menu still works. | No gesture library (no new dependency). | `my-day.ts` styles. |
| 13 | Move: sub-tasks can't move alone; new key in the target, old key redirects (`key_aliases`); status mapped by same name + category, then category, then first; sprint, milestone, custom fields and epic parent cleared; non-member assignee unassigned; epic children detached; time entries, timers and comments follow. **Known gap:** attachments stay in the old project's Drive. | Safe defaults; Drive move needs blob moves (later). | `TicketWorkEndpoints` move section. |
| 14 | Clone: "Copy of …", first status, sub-tasks only for Story/Task/Bug, attachments copied as links to the same files. | No blob copies. | Clone section. |
| 15 | Bulk edit reuses the single-ticket update for each ticket (same permission checks), max 200, returns changed + skipped with reasons. | Identical rules, nothing new to secure. | `/api/tickets/bulk`. |
| 16 | `EndpointWalkTests` seed extended (milestone, checklist, link, to-do). `/watch` is allowed for project Viewers; `/api/my-day/items/` is per-user so not org-checked by the walk (covered by `Week8AccessTests`). | Watching is reading; plans are keyed by user. | `EndpointWalkTests.cs`. |
| 17 | Commits grouped backend / frontend / docs instead of one per task. | Tasks 1–3 share `Ticket`, `TicketsDbContext`, the panel and the board. | n/a |
| 18 | Later: per-milestone health, search inside to-dos (Week 11 search), moving Drive files with a ticket, bulk edit in Board view. | Outside this week's plan. | n/a |
