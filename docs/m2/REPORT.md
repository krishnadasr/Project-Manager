# Milestone 2 full test pass: report (19 Dec 2026)

reviewed: false · Branch `m2-test` · No new features · Not deployed

## Suites (all local, final run)
| Check | Result |
|---|---|
| `dotnet build` | 0 warnings, 0 errors |
| `dotnet test` (all 9 projects) | **159 pass**, 0 fail (was 70 at the start: +89 new) |
| `npm run lint` | pass |
| `ng test` (all) | **26 pass**, 13 files (2 stale specs from weeks 3–5 fixed) |
| `ng build` | initial **120 kB gzip** (budget 250 kB) |
| E2E Playwright, Chromium + WebKit | **pass**: beta flow + 5 M2 flows (sprint, files, health, custom field, time), 3 runs in a row |
| E2E Firefox | **not run**: browser build missing (owner, below) |
| axe WCAG 2.2 A/AA, light + dark, 1280 + 390 px | **0 serious** on Backlog, Edit sprint, Sprints / Estimation / Fields tabs, Drive, ticket attachments, health card, My team, My reports, Timesheet (after fixes) + all M1 screens |
| Memory: two 40 MP PNGs at once | peak **375 MB** (limit 512), both thumbnails made: 40 MP limit kept |

## Backlog (`docs/TEST-PLAN.md`)
148 cases, **0 open**: **89 built**, 31 already covered (weekly / Milestone 1), **28 dropped** with a reason (device-only, cloud-only, visual, or lower risk moved to the new Milestone 3 list).
New test files: `EndpointWalkTests` (every `/api` route: org B → 404, Viewer → 403 on writes, Developer → 403 on PM routes), `DriveBacklogTests`, `ThumbnailBacklogTests`, `ProjectDeleteCascadeTests`, `CustomFieldsBacklogTests`, `SprintRulesBacklogTests`, `TimeBacklogTests`, `TicketRulesBacklogTests`, `DashboardBacklogTests`, `AccountsBacklogTests`, `OrgsBacklogTests`, `PlatformBacklogTests`, `rich-text.spec.ts`, `e2e/m2-flows.spec.ts`, M2 block in `e2e/a11y.spec.ts`.

## Fixes by severity
- **Blocks beta:** none found. No leak between orgs on any route, quota and health numbers match the rules.
- **Data:** custom fields were left behind when a project was deleted for good → fixed (DECISIONS #5).
- **Should fix (a11y serious):** burndown day points unnamed for screen readers; badge text contrast 4.0:1 in light; weekday chips' name didn't match the text → fixed (#6, #7). Badge colour change is visible: owner to compare with the canvas.
- **Dev only:** live bell didn't update through `ng serve` (WebSockets not proxied) → fixed (#3).
- **Later:** notifications of a deleted project kept (#9); pending uploads count toward storage until cleanup (#10); "field doesn't apply" wording (#8). Lower-risk untested cases are in TEST-PLAN "Milestone 3".

## Needs the owner
- `npx playwright install firefox`, then the E2E run in Firefox (download needs your OK).
- After the next deploy: Lighthouse mobile on the new screens (Perf ≥ 85, A11y ≥ 95), the 40 MP upload inside the 0.5 GiB container, real Azure Storage (CORS, SAS, thumbnails), PWA/service worker, cookie flags, and the device checks (iPhone Safari, Android Chrome: paste, camera, touch board). The cloud ones are in `LAUNCH-CHECKLIST`; add the Lighthouse and 40 MP container runs to it.
- Approve the badge colour tweak and DECISIONS #8.

## Next
Merge `m2-test` after review; Milestone 3 list in TEST-PLAN.
