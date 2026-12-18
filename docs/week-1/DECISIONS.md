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

## Tasks 2–5: Accounts, roles, projects, tickets

| # | What | Why | How to undo |
|---|---|---|---|
| 25 | Sign-up asks for the org name on the same form (no separate onboarding step) | The plan says "Sign up (name, email, password, org name)"; one screen is fewer steps | Split into a step-2 screen |
| 26 | CSRF: auth cookie is `SameSite=Lax`, and every non-GET `/api` call must send `X-Requested-With: XMLHttpRequest` (Angular interceptor adds it). No CORS is enabled. | A cross-site form or script can't add a custom header without a preflight; no antiforgery token plumbing needed | Replace with ASP.NET antiforgery tokens |
| 27 | Production needs the SPA and API on one origin (Static Web Apps "linked backend" or a proxy for `/api`). Data-protection keys must be persisted (Blob + Key Vault) in the cloud. | Cookie auth + the CSRF rule above assume same origin; keys sign cookies and email/reset tokens | Owner decision at deploy time (needs Azure) |
| 28 | Org **Members** may create projects (`project.create`) | Requirements say "if the org allows it"; there is no org setting yet. The canvas lists Owner, Admin and PMs, but a PM role exists only inside a project. | Remove `ProjectCreate` from `Permissions.Org[Member]` |
| 29 | Password rule: at least 12 characters, no composition rules; lockout after 5 failures for 15 min; sign-in, sign-up, verify, reset and invite endpoints limited to 10 requests/min per IP (`RateLimits:Auth:PermitPerMinute`) | Canvas says "At least 12 characters"; NIST 800-63B | Change `AccountsModule` options / config |
| 30 | Email in dev is logged as a warning (`DEV EMAIL to …`) by `LogEmailSender`; no mailpit container | No new dependency; the link is in the API log | Add mailpit or a real sender behind `IEmailSender` |
| 31 | Answers that could reveal whether an account exists (forgot password, resend verification) always return 202 | No account probing | n/a |
| 32 | The org claim comes from `LastOrgId` (last org joined/used), falling back to the first membership. No org switcher yet. | One org per user is the beta case | **later**: org switcher (Week 2+) |
| 33 | The org role is read from the database once per request (`CurrentUser`), not from the cookie | A removed or demoted member loses rights immediately | Put the role in claims (faster, but stale until re-sign-in) |
| 34 | Free plan limit counts members **plus pending invites** (10) | Otherwise 10 pending invites could all be accepted into an 11+ org; accept re-checks the limit too | Count members only |
| 35 | Developers and Testers get `ticket.transition.own` (move tickets assigned to them); Team Leads and PMs move any. QA-state rules come later. | Requirements table; QA workflow is Week 2+ | Edit the table in `Permissions.cs` |
| 36 | Adding someone to a project by an email that isn't in the org sends an **org invite**: Viewer → Guest, any other role → Member. The project seat stays "Invite pending" and binds when they join (outbox `MemberJoined`). A PM can do this without `org.members.invite`. | Matches the canvas ("Invite will be sent"); external viewers stay Guests | Require org invite rights, or send Guest always |
| 37 | Project keys: 2–10 letters/digits, starting with a letter; suggested from the name (Mobile app → MA, Payments → PAY, then MA2 …). Every key a project ever had is kept in `projects.keys`, so old keys stay reserved and old ticket links (`/tickets/PAY-3`) resolve to the current key. | Canvas: "Changing the key renumbers nothing: old links keep working" | Drop the keys table and check `projects.key` only |
| 38 | Templates: Scrum, Kanban and Bug tracking start with the 5 default statuses; Generic = To do / In progress / Done; Blank = To do / Done | Plan's default list; canvas hints for Generic/Blank | Edit `WorkflowStatus.For` |
| 39 | Workflow statuses are soft-deleted; deleting one requires a "move tickets to" status, which an outbox event (`StatusDeleted`) applies in Tickets | Modules don't share tables; old activity entries keep the name | Hard delete |
| 40 | Archive needs the key typed; restore any time; "delete for good" is Org Owner only, 30 days after archiving (button disabled until then, server checks too) | Canvas PSArchive | Change `Project.DeleteAfter` |
| 41 | Create project: the workflow section shows the template's statuses read-only; editing happens in Settings → Workflow. "Add a team", icon/colour, blocker escalation and time-logging rules show as "later". | Keeps one workflow editor; teams/rules aren't in Week 1 | Add an inline editor |
| 42 | Ticket numbers come from `tickets.ticket_counters` with `INSERT … ON CONFLICT DO UPDATE … RETURNING` inside the create transaction | Row lock serialises concurrent creates; a failed insert gives the number back. Tested with 20 parallel creates. | Use a sequence per project |
| 43 | Ticket description is light rich text stored as HTML (bold, italic, bullets via `execCommand`) and only shown through Angular's sanitizer (also when loaded into the editor) | No new editor dependency | **later**: a small editor library if formatting grows |
| 44 | Ticket edits save field by field (`PATCH` with only the changed fields). Status needs transition rights, assignee needs assign rights (self or any), everything else `ticket.edit`. Viewers get a read-only panel. | Server is the authority; UI only disables | n/a |
| 45 | Activity log is written by an outbox handler; its id is the outbox message id, so a replay can't duplicate it. The panel refreshes activity ~2.5 s after a save (worker polls every 2 s). | Plan: "activity log from outbox events" | Write activity in the same transaction |
| 46 | A project page (`/projects/:id`) shows a plain ticket list; rows open the side panel | Board/List views are Week 2 | Replace with the Board |
| 47 | Shell **New ticket** opens the create dialog (desktop); the mobile + goes to the full-screen `/tickets/new`. Supersedes #17. | Canvas CreateTicket / MobileCreateTicket | — |
| 48 | Users and roles screen: Projects column, Deactivate and Reassign work are "later"; the permission matrix is read from `/api/permissions` | Not in the Week 1 plan | Add in the admin week |
| 49 | The worker registers `IHttpContextAccessor` (module services expect it; outside a request there's no user) | Found in the UI check: the worker failed to start | Split request-only services out of the modules |
| 50 | **later**: Team Leads adding Developers/Testers to a project (canvas PSMembers note); comments and files on tickets; ticket keyboard navigation (↑/↓ in the panel); sprint field | Not in the Week 1 plan | — |
| 51 | Light theme borders darker than the canvas: `--line` 0.10 → 0.16 navy; `--card-edge`, `--glass-edge` and button `--ge` switched from white to navy at 0.12 / 0.10 / 0.16. Dark theme unchanged. | Owner, 19 Dec: borders were not clear on the cream background (white rims vanish) | Restore the four values in `_tokens.scss` |
