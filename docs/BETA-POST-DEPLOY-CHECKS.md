# Beta v0.1 post-deploy checks
Phase 5 Deploy · Run once now, then again after any redeploy · About 45 min in total

Put this file at `docs/BETA-POST-DEPLOY-CHECKS.md` in the repo.

**Legend**
- **[CC]** Claude Code runs it.
- **[OWNER]** You do it, in the Azure portal, on a phone or by email.
- **[CC+OWNER]** Claude Code prepares it and you confirm.

**Rules for Claude Code**
- These are **checks only**. Change nothing in Azure, do not redeploy, and do not write to production data. Use only the test accounts created in section 1.
- If something fails, write it to the report and suggest a fix on a branch. Never hotfix production.
- `.claude/settings.json` denies `az`. Every Azure check is therefore an owner step, unless the owner allows read-only `az ... show` / `az ... list` commands for this run.

Live URL: `BETA_URL=https://<your-app>` (owner fills this in).

---

## 1. Live app works

**1.1 [CC] E2E on the live URL**
- Run the existing Playwright flow, Chromium and WebKit: `BASE_URL=$BETA_URL npx playwright test`.
- Use 2 test accounts with the `+beta-test` email tag. Use the invite codes the owner gives for this run.
- Expected: all specs pass.
- If verify email can't be automated against real email, mark that step as skipped. Section 1.4 covers it by hand.

**1.2 [CC] Health and headers**
- `curl -sI $BETA_URL/` and `curl -s $BETA_URL/health`. Expected:
  - HTTP 200 and an HTTPS redirect from `http://`.
  - The headers `Strict-Transport-Security`, `Content-Security-Policy`, `X-Content-Type-Options: nosniff` and a `Referrer-Policy`.
  - The health endpoint returns healthy.

**1.3 [CC] No error details leak**
- Call one bad API request: an unknown id, then an unauthenticated call. Expected: ProblemDetails with no stack trace, and 401/404, not 500.
- Check the built JS bundle for secrets: no connection strings and no keys. Expected: nothing found.

**1.4 [OWNER] Real email**
- Sign up with a real address. The verify email arrives within 2 minutes (check spam). The reset-password email also arrives.

**1.5 [OWNER] Live notifications**
- Account A @mentions account B in a comment. B's bell updates without a page refresh.

**1.6 [OWNER] Real phones**
- On an Android phone (Chrome) and an iPhone (Safari), check that these work:
  - sign-in
  - My Day
  - Board, including the "Move to" menu
  - the More page → Profile
  - light/dark
  - "Install app" / "Add to Home Screen"

**1.7 [CC] Cold start**
- After 15+ minutes idle, time the first request to `/health`. Note the number of seconds in the report; this is expected with scale to zero.

## 2. Stay at $0 (all [OWNER] in the Azure portal unless read-only `az` is allowed)

**2.1 [OWNER] Budget**
- In Cost Management → Budgets, create a monthly budget of **$1**, with email alerts at 50% and 100% (actual) and 100% (forecast).

**2.2 [OWNER] Log Analytics**
- In the workspace → Usage and estimated costs → Daily cap, set about **0.1 GB/day**.

**2.3 [OWNER or CC read-only] Container App**
- Min replicas **0**, max replicas **1**, **0.25 vCPU / 0.5 GiB**, Consumption plan.

**2.4 [OWNER or CC read-only] PostgreSQL**
- **Burstable B1MS**, storage **32 GB**, **storage auto-grow OFF**, no high availability, no read replicas.

**2.5 [OWNER] Nothing else is billing**
- In Cost Management → Cost analysis, group by resource. Every line should be $0.00, apart from email at fractions of a cent.
- No Azure Container Registry, no SignalR Service, no Redis and no Static Web Apps Standard.

**2.6 [OWNER] Reminders**
- Weekly: check cost and Container App active hours. The free grant is about 200 active hours a month at 0.25 vCPU.
- Calendar, **Nov 2027**: the free PostgreSQL year ends in Dec 2027; plan the move or the cost.

## 3. Safety

**3.1 [OWNER] Backups**
- PostgreSQL automated backups are on, with 7-day retention.
- Later this month, do one test restore to a new server, then delete that server.

**3.2 [OWNER] Uptime alert**
- In App Insights → Availability, add a standard test on `$BETA_URL/health` every 5–15 min, with an email alert on failure.

**3.3 [OWNER] Clean-up**
- Delete the test accounts (or their org).
- Rotate any secret that was pasted anywhere during setup: the GHCR token, the DB password, the email key.

**3.4 [CC+OWNER] Error watch**
- For 48 h after the first invites, check App Insights → Failures once a day.
- Claude Code can summarise any exceptions you paste in.

## 4. Invite beta teams [OWNER]

**4.1** Pick 2–3 friendly software teams, 3–10 people each.

**4.2** Create one invite code per team lead.

**4.3** Send a welcome note that covers:
- what works now
- what's coming in January (attachments and Drive, health score, time tracking)
- that their data may be reset only with notice
- where to send feedback

**4.4** Set up one feedback place (a Google Form or a shared channel).

**4.5** Book a 15-min call with each lead after their first week.

## 5. Report [CC]

Write `docs/BETA-CHECKS-REPORT.md` on one screen:
- each check with pass / fail / skipped / owner-to-do
- the cold-start seconds
- the failures, each with a suggested fix and a branch name

Commit it on branch `beta-checks` and open a PR. Do not merge.

---

## Prompt to start Claude Code
> Read CLAUDE.md and docs/BETA-POST-DEPLOY-CHECKS.md. The live URL is <BETA_URL>, and the test invite codes are <CODES>. Run every **[CC]** step, read-only, changing nothing in Azure or production. List every **[OWNER]** step as a to-do for me. Write docs/BETA-CHECKS-REPORT.md, commit on branch `beta-checks` and open one PR.
