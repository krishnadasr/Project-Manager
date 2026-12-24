# Week 13 report: insights, onboarding, theming (24 Dec 2026)

reviewed: false · Branch `week-13` · Not deployed

## Done
- **Task 0**: QR code proven by a test reader, platform security log with a burst alert, exports no longer built in memory.
- **Task 1 FR-7.1, 7.5, 8.1, 8.3 to 8.5, 15.5**: cycle and lead time (median, 85th percentile), trend, cumulative flow, Deep dive with drill-down, Git stage times, upcoming milestones, customizable dashboard, activity feeds per project and person.
- **Task 2 FR-13.2 to 13.4**: setup wizard, Getting started card, sample project (delete in one step), activation funnel for operators.
- **Task 3 FR-18**: 5 presets, custom theme builder that blocks unreadable colours and suggests a fix, 3 fonts, corner styles, org glass defaults.
- **Task 4 FR-13.1, 1.5**: Google and Microsoft sign-in, **built and switched off**.

## Checks
| Check | Result |
|---|---|
| `dotnet build` | 0 errors, 0 warnings |
| `Smoke.Security` | 52/52 pass (3 new in `Week13AccessTests`) |
| Week 13 tests | Tickets 7/7 · Orgs 4/4 · Accounts 5/5 (plus 2 existing sign-up tests, because that code moved) · Files export 1/1 |
| `ng test` for the touched areas | 44/44 pass (15 files) |
| `npm run lint` / `ng build` / CSP | pass / 429.3 kB raw, **117.2 kB gzip** (+5.2 kB) / all 19 pages covered |
| UI check | Every new screen opened in the browser. Dashboard, Deep dive, board, theme page, sign-in, funnel and person feed fit 390 px without sideways scroll. **Each screen was looked at in light or dark, not every combination.** Fixed: sample project failed for the browser zone `Asia/Calcutta`, chart labels too small on phones. |

All 8 required tests of the plan pass. Google sign-in is tested with the real handler and a stand-in for Google's servers. **It has never run against real Google or Microsoft.**

## Decisions
36 entries in `DECISIONS.md`. Please look at: the sample counts in the numbers until a real project exists (#16), the custom theme is free until billing ships (#24), two canvas items not built (#15) and one switch (#27).

## Placeholders / shortcuts
- The burst count is per API instance.
- Insights group finished tickets in memory: fine up to about 20,000 tickets in a period.
- `Plans.BillingLive` is `false`.

## Needs you
- When you deploy, take a restore point, then apply: Orgs `Week13Setup` and `Week13Theme`, Projects `Week13Sample`, Tickets `Week13Insights` (plus those of Weeks 10 to 12 if still open).
- Add an Application Insights alert on event id **4102** (sign-in burst). Until then only the email warns you.
- Scan the two-factor QR code once with a real phone (open from Week 12).
- To switch on Google / Microsoft sign-in later (needs brand and domain): create both apps with the callback addresses `https://<domain>/api/auth/external/google/callback` and `.../microsoft/callback`, put `Auth__Google__ClientId`, `Auth__Google__ClientSecret`, `Auth__Microsoft__ClientId`, `Auth__Microsoft__ClientSecret` in Key Vault, then set `Auth__External__Enabled=true`. `App:BaseUrl` must be the public address.
- Your own edits in `docs/LAUNCH-CHECKLIST.md` (items 9 to 14) are still uncommitted; I left them alone.
- Run `graphify update .` (new endpoints, entities and migrations).

## Test phase
The deferred cases are in `docs/TEST-PLAN.md` under Week 13.

## Next
**Milestone 3, the full test pass** (Weeks 7 to 13), then billing. Every non-billing row in `REMAINING-DEVELOPMENT.md` is done, partial with a reason, or proposed for after launch.
