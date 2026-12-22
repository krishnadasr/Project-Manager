# Week 10 build plan: GitHub integration (+ email limits, date bug, QA canvas polish)
Phase 3 Develop · Starts after the Week 9 PR is merged · about 3 h/day
Mode: autonomous · Owner review: once at the end (PR)

**Goal of the week.** A project connects its GitHub repos. Any ticket key in a branch, commit or PR title links it to the ticket automatically. The ticket shows its branches, commits, PRs, review state and build status. PR events can move tickets. GitLab and Azure DevOps come later, behind the same interface (FR-15).

**Read first:** `CLAUDE.md`, `docs/week-9/REPORT.md` + DECISIONS, `REMAINING-DEVELOPMENT.md` (Week 10 row), the requirements doc FR-15. Branch: `week-10` from `main`. Add its push rule.

**Testing (owner's rule):** this week's test files + `Smoke.Security` only. Webhooks and tokens are a security area. Key parsing is core logic, so it gets the required-tests table.

---

## Task 0: Week 9 follow-ups (do these first)
**1. Date bug: `SprintsTests` / `TimeBacklogTests` fail 18:30–24:00 UTC**
- That window is 00:00–05:30 in India, and daytime for US teams, so treat it as a **probable product bug**, not a test bug.
- Find every place that takes "today" from `DateTime.UtcNow.Date` or `DateOnly.FromDateTime(UtcNow)` where the project's or user's time zone should apply.
- Inject `TimeProvider` everywhere. Tests use a fake clock set to 19:00 UTC and 23:59 UTC.
- Fix the code (not only the tests). List every changed call site in DECISIONS.

**2. Email sending limits**
- The Azure Communication Services **Azure-managed domain allows only 5 emails/minute and 10/hour, and that can't be raised**. A custom domain starts at 30/minute and 100/hour, and can be raised.
- With digests plus 10 instant event types, a beta of 20+ people will hit this, and emails will be dropped.
- Build an **email send queue** in the worker:
  - a rate limit from config (default 5/min, 10/h)
  - retry with backoff on 429
  - critical mail first (verify, reset, invite), then mentions and assignments, then digests
  - digests spread across the hour
- Admin sees the queue length. Nothing is ever dropped silently.

**3. QA canvas alignments (DECISIONS #13, #24)**
- Apply the logged differences: case table with IDs and last result, "Finish run", readiness inside Releases, and the inline standup draft.
- List any new screen that still has no canvas board.

## Task 1: GitHub connection (FR-15.1)
- Use a **GitHub App**, not an OAuth app.
  - It gives least privilege, per-repo install, short-lived installation tokens, and signed webhooks. Log this as a deliberate deviation from FR-15.1's wording.
  - Permissions, read-only: Metadata, Contents, Pull requests, Checks, Commit statuses.
  - Events: push, create/delete (branch), pull_request, pull_request_review, check_suite/check_run, status, installation, installation_repositories.
- **Flow:** Project settings → new **Integrations** tab → "Connect GitHub" → GitHub install page → callback → pick repos for this project.
  - Org Owner, Org Admin and the PM can connect and disconnect; checked on the server.
  - One repo can be linked to more than one project in the same org.
- Store: installation id, repo ids and names, and links to projects. **Never store tokens.** Mint installation tokens on demand and cache them in memory below their expiry.
- `IGitProvider` interface with `GitHubProvider`. GitLab and Azure DevOps come later (log them).
- **New runtime package?** Prefer plain `HttpClient` + JWT signing with the built-in .NET crypto. Ask before adding Octokit.

## Task 2: Webhooks and linking (FR-15.2, 15.3)
- `POST /api/integrations/github/webhook`:
  - verify `X-Hub-Signature-256` (HMAC-SHA256, constant-time compare)
  - reject old deliveries
  - store the raw delivery id for idempotency
  - **answer 202 fast** and process through the outbox. GitHub waits 10 s and does **not** retry automatically, and we have cold starts.
- **Reconciliation job:** every hour, and on connect, fetch recent branches, PRs and check status for linked repos, to fill in missed deliveries (scale-to-zero safe).
- **Key matching:**
  - Find ticket keys in the branch name, commit message and PR title/body.
  - Match only **keys of projects in the same org that are linked to that repo**.
  - Ignore unknown keys and keys of other orgs, even when they look valid.
- **Ticket panel → Development section:**
  - branches
  - PRs: state, draft, review state (approved / changes requested), merged, author
  - the last 10 linked commits
  - build status from checks (passed / failed / running)
  - links to GitHub
- Board cards show a small PR/build indicator. Release readiness (Week 9) adds "open PRs" per release.

## Task 3: Automation rules (FR-15.4)
- Per project, in the Integrations tab, off by default for existing projects and on for new ones:
  - PR opened (not draft) → move to **In review**
  - PR merged → move to **Ready for QA**
  - optional: first branch created → **In progress**
- Moves go through the normal workflow and permission rules as a "GitHub" system actor, appear in History, and never move a ticket backwards (no Done → In review).
- A ticket with several PRs moves on the first PR opened. "Merged" means all of its open PRs are merged, or one is merged and the rest are closed.

## Task 4: Cycle-time data (FR-15.5)
- For each ticket, record the timestamps for first commit, PR opened, PR merged and Verified. The charts come in Week 13.
- Show "Coding → Review → QA" durations on the ticket once a ticket has them.

## Required tests (values computed with code)
Smoke tests built this week:

| Case | Input (org has projects PRJ, WEB linked to the repo; ABC is another org's project) | Expected |
|---|---|---|
| Keys (main) | Branch `feature/PRJ-12-login`; PR title `PRJ-12, WEB-3: fix auth` | Links PRJ-12 and WEB-3 |
| Keys (edge) | Commit `fixes ABC-5 and PRJ-999 and prj-12 and XPRJ-12` | ABC-5 ignored (other org); PRJ-999 ignored (no ticket); `prj-12` lowercase links PRJ-12; `XPRJ-12` ignored (word boundary) |
| Webhook (security) | Bad signature, or a replayed delivery id | 401 / no second processing |
| Automation (main) | PR opened → merged on PRJ-12 in "In progress" | In review → Ready for QA, both in History as GitHub |
| Automation (edge) | PR merged on a ticket already Done | Stays Done |
| Date bug (edge) | Fake clock 19:00 UTC, project in Asia/Kolkata | "Today" = next calendar day in IST; the sprint and time tests pass |

Append to `docs/TEST-PLAN.md` (Milestone 3):
- multiple PRs per ticket
- force-push and rebased commits
- branch deleted
- uninstall / repo removed from the installation
- the reconciliation job filling a missed webhook
- token expiry
- check runs from several CI apps
- a renamed repo
- email queue priority and 429 backoff

## Checks and handover
- Fast checks + this week's test files + `Smoke.Security`. Add these cases:
  - a Developer cannot connect a repo
  - org B cannot see org A's Git data
  - webhook data never links across orgs
- UI check (light/dark, 390 px): Integrations tab, Development section, board indicators.
- `docs/week-10/REPORT.md`. Push `week-10` and open the PR "Week 10: GitHub integration".

## Not in Week 10
GitLab and Azure DevOps (later), cycle-time charts (Week 13), search and views (Week 11), writing back to GitHub (comments or status checks from us).

## Owner actions
- **Email (important):** move sending to a **custom domain**, or to another email provider with a free tier, before more beta users join. The Azure-managed domain's 10 emails/hour can't be raised. A custom domain means buying a domain, which is another reason to settle the brand. Any cheap domain also works as a sending-only domain for now.
- **Create the GitHub App** (Settings → Developer settings → GitHub Apps). Use the permissions and events from Task 1, a webhook URL of `<BETA_URL>/api/integrations/github/webhook` and a strong webhook secret.
  - Put the App ID, the private key (PEM) and the webhook secret into Container Apps secrets. Claude Code lists the exact variable names in LAUNCH-CHECKLIST.
  - For local testing, a second "dev" app with a tunnel URL.
- Confirm Week 9 DECISIONS #10 (readiness thresholds 80/95) and #20 (escalation after 2 working days).
- Deploy Week 9 with its three migrations.

## Prompt to start Claude Code
> Read CLAUDE.md, docs/week-10/PLAN.md, REMAINING-DEVELOPMENT.md and last week's REPORT.md/DECISIONS.md. Create branch `week-10` and add its push rule. Do Task 0 first (fix the UTC-date product bug with TimeProvider, build the rate-limited email queue, apply the QA canvas alignments), then Tasks 1 to 4 without stopping. Use a GitHub App with read-only permissions, store no tokens, ask before adding any runtime package. Build the required smoke tests exactly as in the table. Run only this week's test files + Smoke.Security. Log decisions, write REPORT.md, push and open one PR. Do not deploy.
