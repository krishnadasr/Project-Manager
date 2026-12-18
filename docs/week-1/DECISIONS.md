# Week 1 decisions

Judgement calls made while building. Each one has what, why and how to undo it. Items marked **later** are ideas parked for a future week.

## Task 1: Foundations

| # | What | Why | How to undo |
|---|---|---|---|
| 1 | Moved `docs/WEEK-1-PLAN.md` → `docs/week-1/PLAN.md` (same for week 2) | CLAUDE.md and the Week 2 plan expect `docs/week-N/` | `git mv` back |
| 2 | Made the first commit (docs only) on **local** `main` and branched `week-1` from it. `main` is **not pushed**. | The repo had no commits, so there was nothing to branch from. Rule 9 forbids pushing `main`. | Owner pushes `main` once (see SETUP-REPORT), or rebase `week-1` onto any other base |
| 3 | Shared backend code lives in `src/platform` (`Platform.csproj`): base DbContext, tenancy, outbox, `Brand.cs` | It isn't a module, and every module and host needs it | Move the files into a module or rename the folder |
| 4 | Each module has its own `outbox_messages` table in its own schema (`projects.outbox_messages`) | This way the event saves in the same transaction as the module's data. The worker loops over every module's context. | Use one shared outbox schema plus a shared transaction (more complex) |
| 5 | snake_case names come from a 15-line helper in `ModuleDbContext`, not the `EFCore.NamingConventions` package | No new dependency without the owner's OK | Add the package, delete `ToSnake` |
| 6 | Besides the read filter, `SaveChanges` refuses tenant writes when there is no tenant or the `OrgId` doesn't match (on insert, update or delete) | A cross-org write is as costly as a cross-org read | Remove `GuardTenant()` (not recommended) |
| 7 | Created the Projects module early with a minimal `Project` (Id, OrgId, Key, Name, CreatedAt) | The first migration and the tenant test need a real tenant-owned table. Task 4 extends it. | n/a (Task 4 builds on it) |
| 8 | Backend tests run against real PostgreSQL: a fresh database per test class (local docker compose, or the CI service container via `PM_TEST_DB`) | Query filters, `FOR UPDATE SKIP LOCKED` and transactions need the real engine. No Testcontainers dependency. | Swap `TestDb` for Testcontainers |
| 9 | Outbox tests live in `tests/Platform.Tests`; tenant tests in `tests/Smoke.Security` | The platform isn't a module. Tenant isolation must always run. | Move the files |
| 10 | The local dev DB password `pm` is in `docker-compose.yml` and `appsettings.Development.json` | It's only for a local container, not a real secret. Cloud uses Key Vault, and `appsettings.Production.json` is git-ignored. | Move it to user-secrets (`dotnet user-secrets set ConnectionStrings:Db …`) |
| 11 | Glass: every derived value is computed in `core/glass/_glass.scss` with CSS `calc()` from `--gc` and `--gbn` (0..1). The coefficients reproduce the canvas exactly at 60/40. Nav, top bar and tab bar glass follow the **cards** level. | One place, no JS at runtime, set before first paint | Change the coefficients in that one file |
| 12 | Only `prefers-reduced-transparency` forces glass to 0. Low-power mode isn't detected. | Browsers have no reliable low-power API | **later**: add it if a signal appears |
| 13 | The theme is saved in `localStorage` (`pm.theme`). With no saved choice it follows the OS. | No user profile exists yet | Save it to the profile when Accounts lands (Task 2 / Week 2 Appearance) |
| 14 | UI kit = the canvas CSS classes in `styles/_ui.scss` plus thin directives and components (`appButton`, `appField`, `app-card`, `app-avatar`, `app-badge`, `app-icon`, toast). Menus use CDK Menu directly. Dialog and side panel go through the `Overlays` service on CDK Dialog. | Matches the canvas 1:1 with little code. CDK covers focus trap, Escape and the ARIA roles. | Wrap more of it in components if templates repeat |
| 15 | Dev-only `/dev/ui` route shows the whole kit | Lets the owner review light, dark and 390 px in one place | Delete `features/dev` and the route |
| 16 | The left nav shows every canvas item. Areas not built yet show a "Coming …" placeholder. | The canvas wins (rule 5) | Hide the items until they're built |
| 17 | **New ticket** (top bar and mobile +) shows a toast until Task 5 | The button is in the shell design | Task 5 wires up the dialog |
| 18 | The Pulse strip and the desktop-only top bar items are hidden under 768 px | The canvas mobile screens don't have them | CSS in `shell.scss` |
| 19 | The CI preview deploy job runs only on `main` when the repo variable `DEPLOY_ENABLED=true`. Dockerfiles for the API and worker are added. | "Prepared but off" until the owner adds Azure secrets | Set the variable, or delete the job |
| 20 | Root `settings.json` is left untouched | It looks like a Claude Code permission file meant for `.claude/settings.json`. Moving it changes my own permissions, so that's the owner's call. | Owner moves it if intended |
| 21 | xUnit v2 (template default) instead of xUnit v3 | The template default is stable and enough for now | Bump the packages in `Directory.Packages.props` |
| 22 | `dotnet-ef` is a local tool (`.config/dotnet-tools.json`) | Pinned to EF 10, with no global install | `dotnet tool uninstall dotnet-ef` |
| 23 | CLAUDE.md test commands: added `--watch=false` (Angular 22 runs Vitest in watch mode) | CLAUDE.md asked for this fix | Revert the two lines |
| 24 | Styles are **SCSS** (owner's request, 18 Dec): `styles.scss`, partials `_tokens.scss`, `_glass.scss` and `_ui.scss` loaded with `@use`, component styles in `.scss`, and `inlineStyleLanguage: scss`. Theme values stay CSS custom properties, because they switch at runtime; Sass is for structure only. The CDK overlay styles come in via `@include cdk.overlay()`. | Owner asked for SCSS | Rename the files back to `.css` and restore the `angular.json` styles entry |
