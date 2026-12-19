# Billing build plan: billing and plans (high risk: accuracy over speed) — moved to the LAST development week by the owner (19 Dec)
Phase 3 Develop · Starts after the Week 7 PR is merged and the payment provider is chosen · about 3 h/day
Mode: autonomous · Owner review: the PR, then a sandbox walkthrough before anything goes live

**Goal of the week.** Teams can upgrade from Free to Pro or Business, pay per seat yearly, add or remove seats, and cancel. Plan limits are enforced everywhere. All of it runs in the **provider's sandbox**. Live payments are switched on only at the paid launch.

**Default provider: Paddle (merchant of record).** Paddle is the legal seller, so it collects and pays sales tax, VAT and GST worldwide, and handles invoices and refunds. Fee: about 5% + $0.50 per transaction (check the current Paddle pricing page). If the owner picks another provider, only Task 2 changes, because everything sits behind `IBillingProvider`.

Read first: `CLAUDE.md`, `docs/week-7/REPORT.md` and DECISIONS, and the requirements doc (pricing, FR on billing, "fair billing"). Branch: `billing` from `main`, and add its push rule.

**Accuracy rules for this week**
- We **never compute prices, tax or proration ourselves**. We show the provider's preview numbers and store what its webhooks say.
- Our own logic is only: which plan an org is on, how many billable seats it has, and what that plan allows.
- Every money value is stored as integer minor units plus a currency code. Never use floats.
- Webhooks are the source of truth. The browser's "success" page never upgrades anything.

---

## Task 0: Earlier follow-ups
- Read the last weeks' DECISIONS; the requirements doc already answers trial (FR-16.2: 14-day Pro trial, no card), fair billing (FR-16.4: only users active in the billing period) and failed payment (FR-16.7: 14-day grace, then read-only). Follow those over this plan where they differ.

## Task 1: Plans, seats and entitlements (our logic, the high-risk part)
- One `plans.config.ts` / `Plans.cs`, read by the API, the app and the pricing page:
  - **Free:** up to 10 users, 3 custom fields per project, 2 GB.
  - **Pro:** $7 per user per month, billed yearly ($84 per user per year), unlimited users, custom fields and projects, 50 GB.
  - **Business:** $13 per user per month, billed yearly ($156 per user per year), plus Business features (custom brand theme, etc.) and the Business storage figure.
- **Billable seat** = an org member with an active account whose role is not Guest (check the requirements doc's "fair billing" rule, and follow it if it differs). Pending invites do not count toward billing; they still count toward the Free 10.
- An `Entitlements` service answers `can(org, feature)` and `limit(org, key)`. Every existing limit check (users, fields, storage) is switched to it. No plan names appear in feature code.
- **Downgrade and cancel:** at the end of the paid period the org moves to Free. Data is never deleted. Anything over a Free limit becomes **read-only** until it's back under the limit, with a clear banner. Over 10 users: the extra members can sign in read-only until the Owner removes people or upgrades.
- **Trial:** the trial banner per canvas, 14-day Pro trial, no card needed. Trial end → Free unless paid. Use the trial length from the requirements doc if it's set there.

## Task 2: Provider integration (Paddle sandbox)
- `IBillingProvider` interface. `PaddleBillingProvider` uses Paddle Billing (v2 API) and Paddle.js overlay checkout. **No new runtime package without the owner's OK.** Use plain `HttpClient` for the API, and load Paddle.js from Paddle's CDN with the CSP updated for its hosts.
- Upgrade flow: Admin → Billing → choose plan → seat count (defaults to current billable seats) → Paddle checkout → webhook → plan active.
- **Seat changes:** adding a member to a paid org updates the subscription quantity with the provider's proration ("prorated immediately"). The provider previews the amount, and the UI shows that number before confirm. Removing a member lowers the quantity for the next renewal (or a credit, per the "fair billing" rule).
- **Webhooks:**
  - verify the signature
  - store the raw event
  - process it idempotently by event id
  - handle out-of-order events by `occurred_at`
  - go through the outbox
  - Events: subscription created, updated, canceled, past_due; transaction completed, payment failed.
- Billing page: current plan, seats, next renewal date and amount (from the provider), payment method update, invoices (the provider's links), cancel.
- **Past due:** a banner for the Owner and Admins. After the provider's retry period ends, the org is downgraded as described in Task 1.
- Only the Org Owner (and Org Admin if the requirements doc says so) can see or change billing. This is checked on the server and added to `Smoke.Security`.

## Task 3: Pricing page and in-app upgrade prompts
- The pricing page switches from "Free during beta" to real checkout **only when a flag is on**, which stays off until the paid launch.
- The existing limit messages (11th user, 4th field, storage full) link to Billing with the plan that removes the limit.

## Required tests (values computed with code)
Smoke tests built this week:

| Case | Input | Expected |
|---|---|---|
| Seats (main) | Pro org: 12 active members, 2 Guests, 1 pending invite | billable seats **12** |
| Limits (main) | Free org with 10 users invites an 11th | blocked with upgrade link; on Pro, allowed |
| Webhook (edge) | Same `subscription.updated` event delivered twice | processed once, one audit row |
| Webhook (security) | Bad signature | 401, nothing stored |
| Downgrade (edge) | Pro org with 5 custom fields in a project is canceled | at period end: Free, fields 4 and 5 read-only, no data lost |

Reference values for display checks (computed): 12 Pro seats yearly = **$1,008**. At about 5% + $0.50 the fee is about **$50.90**, which leaves about **$957.10**. 25 Business seats yearly = **$3,900**. 11 Pro seats = **$924**. Proration amounts always come from the provider preview. Assert that we **show the provider's number**, never our own calculation.

Append to `docs/TEST-PLAN.md` (launch test phase):
- out-of-order webhooks
- payment failed → past_due → recovered
- payment failed → past_due → downgraded
- trial end
- seat increase and decrease mid-term
- currency display in INR, EUR and USD
- tax shown by the provider for an EU and an Indian address
- cancel and reactivate
- refund webhook
- Business-only features locked on Pro
- the live flag stays off in production

## Checks and handover
- Fast checks + this week's billing tests + `Smoke.Security`. Billing tests must pass before merge, every week from now on (the money rule).
- A **sandbox walkthrough script** in `docs/billing/SANDBOX.md` for the owner: upgrade, add a seat, remove a seat, failed card, cancel. Use the provider's test cards.
- `docs/billing/REPORT.md`. Push `billing` and open the PR "Billing and plans (sandbox)".

## Not in this billing week
Live payments (paid launch only), coupons and discounts, monthly billing, multiple currencies set by us (the provider localises), usage-based pricing.

## Owner actions
- **Choose the provider** and create a **Paddle sandbox account** (free). Paddle verifies the business before live payments; start that early, because it can take days.
- Give the sandbox API key and webhook secret as Container Apps secrets, never in the repo.
- Decide the **billing country** and the legal seller name (needed for Paddle verification and `legal.config.ts`).
- Confirm the fair-billing rule, the trial length and the Business storage figure.

## Prompt to start Claude Code
> Read CLAUDE.md, docs/billing/PLAN.md and last week's REPORT.md/DECISIONS.md. Create branch `billing` and add its push rule. Do Tasks 0 to 3 against the Paddle sandbox, following the accuracy rules: no own price/tax/proration maths, integer minor units, webhooks as truth. Add no runtime package without asking. Run this week's billing tests + Smoke.Security. Write SANDBOX.md and REPORT.md, push and open one PR. Never enable live payments.
