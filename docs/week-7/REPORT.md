# Week 7 report: landing site, pricing, legal pages (19 Dec 2026)

reviewed: false · Branch `week-7` · Not deployed

## Done
- **Task 0** `/app` move with 301s and noindex, static prerender (18 pages), `BRAND` everywhere.
- **Task 1** Header/footer, Home, Features (5 pages from `features.ts`), Pricing from config (Free 10 users, Pro $7, Business $13 yearly; paid plans "Free during beta" + Notify me), About, Contact (saved, emailed, rate limited, honeypot), 404, Join the beta with double opt-in, Admin inbox. No testimonials, logos or stats (the quotes section stays hidden while empty). Real screenshots from the app.
- **Task 2** Privacy, Terms, Cookies, Acceptable use, Subprocessors, DPA from `legal.config.ts` (all `[PLACEHOLDER]`) and `services.ts`; Last updated, version, change log, draft banner.
- **Task 3** Title, description, canonical, OG/Twitter, JSON-LD (Organization, SoftwareApplication + offers, FAQPage on Pricing only); sitemap + robots from the registry; consent banner (Consent Mode v2 denied by default, 6 months, Cookie settings link); GA4 only on marketing pages after Accept; Search Console meta from config; build fails on a page without a description.
- **Task 4** Terms/Privacy links on sign-in, "I agree" + stored version on sign-up and invite accept; Profile → Your data: Download (JSON) and Delete account (blocked for a sole Owner).

## Checks
| Check | Result |
|---|---|
| `dotnet build` | 0 warnings |
| `Smoke.Security` | 35/35 pass |
| `MarketingFormsTests` (Accounts), `OrgsBacklogTests` | 4/4, 6/6 pass |
| `ng test` marketing + accounts | 6 pass |
| `npm run lint`, `check:pages`, `check-csp` | pass (18 pages, 19 HTML files) |
| `ng build` | initial 138 kB gzip (raw-size warning, DECISIONS #15) |
| UI check, 18 pages × light/dark × 390/1280 | no horizontal overflow, images load; header wraps to 3 short rows at 390 |

## Decisions
16 in `DECISIONS.md`; **#1–#3 are the Task 0 defaults to confirm**, #2 is a new dependency.

## Needs you
- Brand name + domain (turns on indexing), billing country, all legal `[PLACEHOLDER]`s and a legal review, About story.
- Confirm `/app` + SSR before any deploy.
- Set `GA4_ID`, `SEARCH_CONSOLE_TOKEN` (`services.ts`), and `Marketing:OwnerEmail`, `Admin:Emails` in user-secrets / Key Vault.
- Business storage figure (shows 50 GB "to be raised").

## Test phase
Launch items added to `docs/TEST-PLAN.md` ("Week 7"): Rich Results, OG previews, Lighthouse, axe, cross-browser, link crawl, consent in EU/UK, GA events, deployed redirects, legal review.

## Next week
Per the build plan; after the brand is chosen, flip `INDEXABLE` and regenerate the OG cards.
