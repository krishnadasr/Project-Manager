# Week 1 · Task 1 setup report (for owner review)

Branch `week-1`. Task 1 is done; Tasks 2 to 5 wait for your OK.

## What's set up
**Repo**
- Layout from CLAUDE.md: `src/web`, `src/api`, `src/worker`, `src/modules/Projects`, `src/platform` (shared code), `tests/Smoke.Security`, `tests/Platform.Tests`.
- `.editorconfig`, `.gitattributes` (LF), `Directory.Build.props` (nullable on, warnings as errors, code style enforced in build), central package versions.

**Backend (.NET 10, EF Core 10, PostgreSQL 17)**
- `ModuleDbContext` base: one schema per module, snake_case names, global `OrgId` query filter on every `IOrgScoped` entity. It also refuses writes with no tenant or into another org.
- `ITenantContext` reads the `org_id` claim of the signed-in user. With no user, it returns nothing.
- Outbox: `IOutbox.Add()` queues the event in the same DbContext, so it commits in the same transaction. The worker host polls every module's `outbox_messages` with `FOR UPDATE SKIP LOCKED` and marks rows processed (no handlers yet).
- First migration: `projects` schema with `projects` and `outbox_messages`. In Development the API applies migrations at startup.
- `GET /api/health` returns ok. ProblemDetails is on.

**Frontend (Angular 22, SCSS, zoneless, strict, OnPush, ESLint incl. a11y rules)**
- Tokens: light and dark CSS variables copied from the canvas (`styles/_tokens.scss`).
- Glass: two levels (cards 60, buttons 40). Every derived value is calculated in one file, `core/glass/_glass.scss`, and matches the canvas at the defaults. An inline script in `index.html` sets theme and glass before first paint. Reduced transparency forces 0.
- Shell from the canvas: glass left nav, top bar (search, New ticket, theme switch, bell, avatar), collapsible Pulse strip (placeholder numbers), mobile tab bar (My Day, Dashboard, +, Board, More) under 768 px.
- Shared UI: button / icon button, card (rim, sheen, tint, spotlight, clear), field (input, select, textarea), menu (CDK), dialog and side panel (CDK), toast, avatar, badge, and the icon set from the canvas.
- `BRAND` constant (`core/brand.ts`, `Platform/Brand.cs`), currently `[BRAND]`. PWA manifest and service worker (production builds).
- Lazy placeholder routes for every nav item. **`/dev/ui`** (dev only) shows the whole UI kit.

**CI** (`.github/workflows/ci.yml`): on every push, backend build + `Smoke.Security` against a Postgres service, and web `npm ci` + lint + build. The preview deploy job is prepared but runs only when the repo variable `DEPLOY_ENABLED=true`, on `main`, with the Azure secrets.

## Checks run (18 Dec)
| Check | Result |
|---|---|
| `dotnet build ProjectManager.slnx` | ✅ 0 warnings |
| `dotnet test tests/Smoke.Security` (tenant isolation) | ✅ 3/3 |
| `dotnet test tests/Platform.Tests` (outbox same transaction) | ✅ 3/3 |
| `npm run lint` | ✅ clean |
| `npx ng build` | ✅ initial 80 KB gzip (budget 250) |
| `ng test` theme spec | ✅ 2/2 |
| Manual: API + worker run | ✅ health ok; worker processed a test message |
| UI check (in-app browser) | ✅ light, dark, 390 px; side panel + Escape; no horizontal scroll |

## How to run
```powershell
docker compose up -d db
dotnet tool restore
dotnet run --project src/api        # http://localhost:5080/api/health (applies migrations)
dotnet run --project src/worker     # outbox poller
cd src/web; npm ci; npm start       # http://localhost:4200, UI kit at /dev/ui
```
Tests: `dotnet test tests/Smoke.Security`, `dotnet test tests/Platform.Tests`, `cd src/web; npx ng test --watch=false --include "src/app/core/**/*.spec.ts"`.
New migration: `dotnet ef migrations add <Name> --project src/modules/<Module> --startup-project src/api --output-dir Infrastructure/Migrations`.

## Needs you
1. **Push `main` once.** The repo had no commits, so I made a docs-only first commit on local `main`. Rule 9 stops me pushing it, and the end-of-week PR needs `main` on GitHub as its base. Run `git push -u origin main`.
2. **`settings.json` at the repo root** looks like a Claude Code permissions file. Claude Code only reads it at `.claude/settings.json`, so its allow/deny rules aren't active now. Move it if that was the intent (decision 20).
3. Azure secrets and `DEPLOY_ENABLED` when ready. The deploy job expects the `AZURE_STATIC_WEB_APPS_API_TOKEN` and `AZURE_CREDENTIALS` secrets, plus the `ACR_NAME`, `RESOURCE_GROUP`, `API_APP` and `WORKER_APP` variables.

## Placeholders
`[BRAND]` name and domain; Pulse strip numbers; org switcher shows "My org"; avatar; New ticket shows a toast; all nav pages except `/dev/ui` show "Coming …".

## Judgement calls
24 in `docs/week-1/DECISIONS.md`. The ones worth a look: #2 (local main), #4 (outbox per module schema), #6 (write guard), #11 (glass derivation), #20 (settings.json).
