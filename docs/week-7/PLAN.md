# Week 7 build plan: landing site, pricing and legal pages
Phase 3 Develop · Starts after the Milestone 2 report is reviewed and its PR merged · about 3 h/day
Mode: autonomous · Owner review: once at the end (PR), plus a legal check by a qualified person before paid launch

**Goal of the week.** A public, SEO-ready marketing site, built from the canvas pages "Design · Marketing". It needs the home page, features, pricing, about, contact, the legal pages and a 404. People can join the beta waitlist or sign up with an invite. Analytics and Search Console go in with consent. **No billing yet** (Week 8).

Read first: `CLAUDE.md`, `docs/m2/REPORT.md`, the requirements doc (scope, pricing, SEO and privacy sections). Branch: `week-7` from `main`, and add its push rule.

Testing (owner's rule): this week's test files + `Smoke.Security` only. Marketing pages get build-time checks (below), and the heavy SEO and a11y audit waits for the launch test phase.

---

## Task 0: Decisions to confirm in the PR (build with the default, log it in DECISIONS)
- **URL layout (default):**
  - Marketing pages sit at the root: `/`, `/features/...`, `/pricing`, `/about`, `/contact`, `/legal/...`.
  - The app moves under `/app/...`, and every old app URL gets a 301 redirect to its new place, so beta links keep working. This is a live URL change, so **the owner confirms it before deploy**.
  - Alternative later: an `app.` subdomain once a domain is bought.
- **Rendering:**
  - Marketing pages are **prerendered static HTML** at build time, using Angular's built-in SSG / prerender. They are served from the same container, so it stays $0.
  - This adds the `@angular/ssr` build package, which needs the owner's OK in the PR.
  - The app stays client-rendered.
- **Brand:**
  - Everything reads `BRAND` (name, domain, email). It stays a placeholder until the owner picks a name.
  - Pages carry `noindex` until the real domain and brand are live, so Google never indexes the temporary Azure URL.

## Task 1: Marketing shell and pages (from the canvas)
- Header (logo, Features, Pricing, Sign in, "Join the beta"), footer (product, company and legal links, and the copyright with `BRAND`). Light and dark, mobile.
- **Home:**
  - The hero says who it's for: software teams. The key differences are the Super Dashboard + health score, deep QA states, sprints, and the Drive.
  - Show product screenshots taken from the real app with demo data, in light and dark.
  - Then a "how it works" section, then a call to action.
- **Features:** pages that pull every feature from one registry (`marketing/features.ts`): Dashboard & health score, Sprints & backlog, QA workflow, Files & Drive, Time tracking.
- **Pricing:**
  - Free (10 users), Pro $7, Business $13, per user per month billed yearly, read from one pricing config. It shows the plan limits from that config: custom fields, storage.
  - Until billing ships, paid plans show "Free during beta" and "Notify me".
- **About**, **Contact** (a form saved to the DB, plus an email to the owner; rate limited, honeypot, no captcha cost), **404**.
- **Join the beta / waitlist** form: email, team size, role. Double opt-in email. Owner sees entries in Admin.
- **Content rules:**
  - Claude drafts all copy with `reviewed: false`.
  - **No made-up testimonials, customer logos, user counts or stats.** Leave a placeholder section with no content until there are real quotes.

## Task 2: Legal pages (templates, owner + legal check before paid launch)
- `/legal/privacy`, `/legal/terms`, `/legal/cookies`, `/legal/acceptable-use`, `/legal/subprocessors` (Microsoft Azure, the email provider and analytics, each with its region), `/legal/dpa`. The DPA is a summary page with "available on request" for Business customers.
- One `legal.config.ts` holds the company name, address, contact email, governing law and country. All of these are `[PLACEHOLDER]` until the owner decides the billing country and registration.
- Pages generated from the **services config**: enabling a service (analytics, email, payments) adds it to Privacy and Subprocessors automatically.
- Each page shows "Last updated" and a version. Changes to Terms or Privacy are logged.
- A banner on every legal page in non-production: "Draft, not legal advice, pending review".

## Task 3: SEO, analytics, consent
- Each page gets a unique title and description, a canonical tag, Open Graph and Twitter cards (images generated from the design at build time), and JSON-LD:
  - `Organization` and `SoftwareApplication` with `offers` from the pricing config
  - `FAQPage` only where a real FAQ shows on the page
- `sitemap.xml` and `robots.txt` are generated from the page registry. App routes (`/app/...`) are disallowed and noindex.
- **Consent:**
  - A small consent banner: necessary only by default; analytics only after "Accept".
  - Google Consent Mode v2 defaults set to denied before any tag loads.
  - The consent choice is stored for 6 months, and a "Cookie settings" link sits in the footer.
- **GA4** (marketing pages only, and only with consent) with events for `join_beta_submit`, `signup_start`, `pricing_view` and `contact_submit`. Search Console verification uses an HTML meta tag from config.
- Performance budget on marketing pages: LCP < 2.0 s on 4G and CLS < 0.05. Images in AVIF or WebP with width and height set. One font file, preloaded.

## Task 4: App-side links
- The app's sign-in and sign-up link to Terms and Privacy. Sign-up has a "I agree to the Terms" checkbox, and the version accepted is stored per user.
- Profile → "Download my data" (a JSON export of the user's own data) and "Delete account" (Owner must transfer the org first). Privacy needs both.

## Required tests (this week's files)
| Case | Expected |
|---|---|
| Build-time page check (main) | Every page in the registry has a title, description, canonical and one H1, and appears in the sitemap |
| Build-time page check (edge) | A page missing a description fails the build |
| Consent (main) | No GA request before "Accept"; GA loads after it |
| Redirect (security/edge) | `/board/123` → 301 → `/app/board/123`; `/app/...` is noindex and not in the sitemap |
| Waitlist | Duplicate email → one row, no second email; honeypot filled → silently dropped |

Append to `docs/TEST-PLAN.md` for the launch test phase: full SEO validation (Rich Results test, every OG image), Lighthouse on every marketing page, axe, cross-browser, broken links, consent in EU/UK, and the legal page review.

## Checks and handover
- Fast checks + this week's tests + `Smoke.Security` (data export returns only my data; delete is blocked for the sole Owner).
- UI check: every marketing page in light and dark, at 390 px and desktop, against the canvas.
- `docs/week-7/REPORT.md`. Push `week-7` and open the PR "Week 7: landing site, pricing, legal pages".

## Not in Week 7
Billing, checkout and invoices (Week 8). Blog and content marketing (after launch). Real testimonials (once the beta gives them). Buying the domain (owner).

## Owner actions this week
- **Pick the brand name and buy the domain** if possible. The landing site is the point where a placeholder name starts to hurt (SEO, emails, trust).
- Decide the **billing country / registration**. Legal pages and the payment provider both depend on it.
- Give the real contact email and company details for `legal.config.ts`.
- Confirm the `/app` URL move and the `@angular/ssr` package in the PR.
- Book a legal review of Terms and Privacy before the paid launch (not needed for the free beta).

## Prompt to start Claude Code
> Read CLAUDE.md, docs/week-7/PLAN.md and docs/m2/REPORT.md. Create branch `week-7` and add its push rule. Do Tasks 0 to 4 without stopping, building from the "Design · Marketing" canvas boards. Use the defaults in Task 0 and log them for my confirmation. Write no testimonials, logos or stats that aren't real. Keep every legal detail as [PLACEHOLDER] from legal.config.ts. Run only this week's test files + Smoke.Security. Write REPORT.md, push and open one PR. Do not deploy.
