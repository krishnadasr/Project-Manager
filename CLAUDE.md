# CLAUDE.md: project management SaaS for software teams

> Brand name is not chosen yet. Use the constant `BRAND` (frontend `src/app/core/brand.ts`, backend `Brand.cs`) everywhere. Never hard-code a name or domain.

## What we are building
A SaaS project-management app for **software teams only**: tickets, boards, sprints, QA/test runs, Git links, time, a Super Dashboard and a Project Drive. Sold with a Free tier (10 users) and Pro ($7) / Business ($13) seat plans.

- Requirements (FR-n numbers): https://claude.ai/artifact/Rq2Ce8hJSVJJZBFEhsstrs
- Design canvas (light + dark, desktop + 22 mobile screens): https://claude.ai/artifact/6uTdkV2Et9oocWkHSPLPQ8
- Build plan (31 Dec beta, Feb paid launch): https://claude.ai/artifact/D8uUe1WB6yUUqe66GkdYAd
- Phase: **3 Develop**. Design approved 17 Dec 2026. Milestone 1 = private beta v0.1 live **31 Dec 2026**.

## Project rules (never break)
1. Build only what the current week plan lists. New ideas go to `docs/week-N/DECISIONS.md` as "later".
2. Stack is fixed (table below). No new runtime dependency without the owner's OK.
3. Every query is scoped by `OrgId` (tenant). No endpoint returns data from another org. This is tested every week.
4. Permissions are checked on the server, never only in the UI.
5. Match the design canvas. When code and canvas disagree, the canvas wins unless DECISIONS.md says why.
6. All colours, radii, shadows and glass values come from CSS variables (tokens). No raw hex in components.
7. Light and dark theme for every screen. Mobile (390 px) for every screen.
8. Testing follows the **Testing rules** below: limited during the week, full only at milestones.
9. Never push to or merge into `main`, never deploy, never skip or weaken a failing test.
10. Secrets only in user-secrets / Azure Key Vault. Never in the repo or the client.

## Stack
| Layer | Choice |
|---|---|
| Frontend | Angular 22, standalone components, signals, PWA (service worker), native `animate.enter` / `animate.leave` + small SCSS |
| UI kit | Own components on design tokens (Angular CDK for overlays, a11y, drag-drop) |
| Backend | .NET 10 LTS, ASP.NET Core minimal APIs, modular monolith |
| Data | PostgreSQL (Azure Database for PostgreSQL Flexible Server), EF Core 10, one schema per module |
| Auth | ASP.NET Core Identity, cookie auth for the SPA, email verification |
| Async | Transactional outbox table + background worker (same repo, separate host) |
| Realtime | SignalR (Azure SignalR Service in cloud) |
| Cache | Redis (cloud only; in-memory locally) |
| Files | Azure Blob Storage (January, Drive/attachments) |
| Hosting | Azure Container Apps (API + worker), Azure Static Web Apps (SPA) |
| CI | GitHub Actions: fast checks on every push, preview deploy from `main` |
| Local | Docker Compose: PostgreSQL 17 (+ Azurite later) |

## Folder structure
```
/src
  /web                      Angular 22 app
    /src/app/core           auth, http, tenant, theme, brand, glass
    /src/app/shared         ui components (button, card, input, menu, dialog, side-panel, pulse-strip)
    /src/app/features/<area>   accounts, projects, tickets, board, my-day, dashboard, notifications, profile
  /api                      ASP.NET Core host
  /worker                   outbox worker host
  /modules/<Module>         Accounts, Orgs, Projects, Tickets, Comments, Notifications, Dashboard
     Domain/ Application/ Infrastructure/ Endpoints/
/tests
  /Modules.<Module>.Tests   one xUnit project per module
  /Smoke.Security           auth, permissions, tenant isolation (always run)
/docs
  TEST-PLAN.md              everything deferred to the milestone test pass
  week-N/PLAN.md, DECISIONS.md, REPORT.md
```

## Commands
```
docker compose up -d db                 # local PostgreSQL
dotnet build                            # backend build
dotnet test tests/Modules.Projects.Tests        # ONE module's tests
dotnet test tests/Smoke.Security                # security smoke (every week)
dotnet test                             # FULL suite: milestone only
cd src/web && npm run lint && npx ng build
npx ng test --watch=false --include "src/app/features/projects/**/*.spec.ts"   # ONE area's specs (Vitest)
npx ng test --watch=false               # FULL suite: milestone only
```
Check the exact Angular test-runner flags for the installed version (Angular 21+ uses Vitest by default) and fix these lines if they differ.

## Testing rules (owner's rule, 17 Dec)
Testing is the slowest part, so during a week we test **only what was built that week**.

**During the week (fast checks, a few minutes):**
- Build + lint + type-check for the whole repo (cheap, catches breakage).
- Write unit tests next to the code you build, **one test file per feature/area** (e.g. `projects.service.spec.ts`, `CreateProjectTests.cs`).
- Run **only the test files for the area you changed**. Do not run the full suite.
- Each feature gets its main case + one edge case. The rest of its cases go to `docs/TEST-PLAN.md`.
- UI check = only the screens built that week: alignment, spacing, light/dark, 390 px mobile. Compare to the canvas board. No full visual sweep.
- **Always run** `tests/Smoke.Security` (sign-in, role checks, tenant isolation). Small and fast; a leak between orgs is the most costly bug we can ship.

**Not during the week:** full unit suite, E2E (Playwright), accessibility audit, Lighthouse, cross-browser/device sweep, load tests, coverage targets. These are listed in `docs/TEST-PLAN.md`.

**At each milestone / phase end (e.g. 29 Dec for v0.1):** full unit suite, E2E of key flows, a11y + Lighthouse, devices, security basics. Fix by severity, re-run only what the fixes touched.

## Design tokens (CSS variables, set on `:root` / `.dark`)
- Light: `--bg #FAF6EF`, `--pri #1B2F5C`, sand `#C9A36B` (decoration only), sand text `#7A5C2E`, Blocked `#B91C1C`.
- Dark: `--bg #0A0A0B`, cards `#161618`, `--pri #9DB8E6`, sand accent `#E6C99A`. Dark buttons: solid fill `#1C1C1F` (primary solid `--pri`), glass only as a thin gradient rim on the border.
- Light buttons: gloss gradient, shadow `0 1px 2px` at 5% (primary `0 1px 3px` at 16%).
- Cards: rim light + top sheen + status tint + cursor spotlight; clear glass only on the Project health card.
- **Glass strength (FR-18.2):** two levels 0-100, cards (default 60) and buttons (default 40). All glass values (blur, alpha, sheen, rim) are derived CSS variables computed from these two numbers in one place (`core/glass`). Set them on `:root` **before first paint** (inline script reads localStorage). `prefers-reduced-transparency` or low-power mode forces 0.
- Copy the exact values from `/design-tokens` exported from the canvas "Design · Foundations" page.

## Conventions
- Backend: modules talk only through their public `Application` interfaces or outbox events. No cross-module DB joins.
- Every entity has `OrgId`; a global EF query filter applies it. Tests prove it.
- API errors use ProblemDetails. IDs are UUID v7.
- Frontend: standalone components, signals, `OnPush`, lazy routes per feature, typed reactive forms.
- Accessibility: WCAG 2.2 AA, keyboard reachable, visible focus, labels on icon buttons.
- Performance budget: initial JS < 250 KB gzip, LCP < 2.5 s on 4G.

## Definition of done (per task)
- Matches its canvas board in light + dark, desktop + mobile.
- Server-side permission check + OrgId filter.
- The area's test file(s) pass; `Smoke.Security` passes; build + lint pass.
- Remaining cases written into `docs/TEST-PLAN.md`.

## Git and working mode
- One branch per week: `week-N` from `main`. Commit per task: `feat(projects): create project (FR-3.1)`.
- Work through all tasks without stopping. Judgement calls go to `docs/week-N/DECISIONS.md` (what, why, how to undo).
- Stop only for: a rule conflict you cannot resolve, a check failing after 3 honest attempts, or anything that needs the owner's accounts, secrets or money. Then continue with other tasks.
- End of week: fast checks pass, `docs/week-N/REPORT.md` (one screen: done, decisions, blockers, placeholders, test-phase list, next week), push `week-N`, open one PR (not merged).
- Text Claude writes for users carries `reviewed: false` until the owner approves it.

## Knowledge Graph Workflow (Graphify)
A code graph of the whole repo lives in `graphify-out/` (git-ignored, built locally; `.graphifyignore` keeps out bin/obj, node_modules, dist and lock files).
- **Graph first.** Before grep, find or opening raw C#/TypeScript files, ask the graph: `graphify query "<question>"`, `graphify path "A" "B"`, `graphify explain "X"`, `graphify affected "X"` (blast radius). A targeted query costs far fewer tokens than the ~5k-token `graphify-out/GRAPH_REPORT.md`; read the report only for a whole-repo architecture overview (god nodes, communities). For text under a heading in `docs/`, `graphify section "<heading>"` prints just that section. Put this graph-first rule in every subagent prompt that explores code.
- **Trace bugs end to end** with graph paths: Angular component → feature API client (`projects.api.ts`, `tickets.api.ts`, `core/api/work.ts`) and its DTO interfaces → .NET endpoint class (`<Module>/Endpoints/*Endpoints.cs`) → `Application` interface or service → EF Core entity and `*DbContext`. The graph has no edge for the HTTP hop itself (it is only a URL string), so cross it by grepping that one route string, then continue in the graph on the other side.
- **Open full source files only** after the graph has given you the exact target nodes and their blast radius (`graphify affected`).
- **Keep it fresh.** After major refactors, new endpoints or schema/migration changes, remind the user to run `/graphify . --update` (or `graphify update .`, code only, no LLM). The report header names the commit it was built from. Git hooks rebuild it after each commit; after uncommitted edits you still need, run `graphify update .` yourself.
