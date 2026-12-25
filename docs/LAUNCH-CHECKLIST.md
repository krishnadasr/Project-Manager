# Launch checklist: private beta v0.1 (31 Dec 2026)

Status: **the private beta is live (owner deploy, 19 Dec 2026).** The Weeks 3 + 4 update (sprints, attachments, Drive) ships with `docs/BETA-UPDATE-DEPLOY.md`. What is still open is under §3 Post-deploy.

## 1. Test pass (Task 5): results

| Check | Result |
|---|---|
| `dotnet test` (all 9 projects) | 39 pass, 0 fail |
| `ng test` (all specs) | 17 pass, 0 fail |
| Must-for-beta cases (auth, permissions, tenant isolation, numbering, invite limit) | Added and passing: lockout (423), auth rate limit (429), duplicate email in any case (409), Developer can't move others' tickets (403), CSRF header required (400), My Day / Pulse / Dashboard never show another org's tickets, numbers per project, beta invite code, Secure cookie behind the proxy, signing keys in the DB |
| E2E, Playwright, Chromium + WebKit | Pass (twice in a row): sign up → verify → create project → invite a developer → create ticket → move on the board → @mention → live bell + Notifications page |
| axe, WCAG 2.2 A/AA | 0 violations: Sign in, My Day, Board, Dashboard, Notifications, Profile × light/dark × 1280/390 px |
| Lighthouse (production build, gzip, local) | Sign in: mobile Perf 97 · A11y 100 · Best Practices 100 · LCP 2.4 s. My Day / Board / Dashboard: mobile 95, LCP 2.7 s (slow-4G simulation); desktop 100 |
| Initial JS | 118.9 KB gzip (budget 250 KB) |
| Security basics | API: `nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy`, CSP, no `Server` header, HSTS outside dev. Cookie: HttpOnly, SameSite=Lax, Secure over https (incl. behind ingress). Auth rate limit 10/min per client IP. No secret patterns in the SPA bundle. SPA: CSP with script hashes (checked in CI), HSTS, nosniff, no framing. |

### Fixed, by severity
**Blocks beta (fixed)**
1. Behind Container Apps ingress, the API saw plain http and the ingress IP. The auth cookie lost `Secure`, and every user shared one auth rate-limit bucket (10 sign-ins a minute for the whole beta). Fix: forwarded headers, last hop only.
2. Signing keys (cookies, verify/reset links) lived in memory, so every deploy or restart signed everyone out and broke emailed links. Fix: key ring in PostgreSQL (`accounts.data_protection_keys`).
3. No sign-up gate. Fix: beta invite codes (`Beta:SignupCodes`). Joining by teammate invite still works without a code.

**Should fix (fixed)**
4. Chrome recorded no Largest Contentful Paint (fade-in started at opacity 0), so Lighthouse Performance was 0 and real-user LCP was missing.
5. The API sent no security headers.
6. Accessibility: the account menu's label didn't include its visible initials (WCAG 2.5.3); the mobile "More" link text.
7. `dotnet test` exited with an error for the shared TestSupport library.
8. No `robots.txt` or meta description.

**Later (open, not blocking)**
- Mobile LCP 2.7 s on signed-in screens in Lighthouse's slow-4G run (budget: 2.5 s on 4G). Re-measure on the deployed Static Web Apps (HTTP/2, brotli, long-cache headers) before deciding on work.
- E2E is not in CI yet (needs Postgres + API + worker + SPA in the job).
- The rate limiter is per API replica. Fine at 1 replica; use a shared store (Redis) when scaling out.
- Signing keys are stored unencrypted in the DB. Wrap them with a Key Vault key (needs the owner's OK for `Azure.Extensions.AspNetCore.DataProtection.Keys`).
- Npgsql logs a harmless `libgssapi_krb5` message in the Linux container (Kerberos is not used).

## 2. Deploy runbook: $0 shape (owner goal, 19 Dec; week-3 Task 0). Run by the owner on 19 Dec (log: `docs/DEPLOY-AZURE.md`)

One Azure Container App serves the SPA (from `wwwroot`) **and** the API on one origin, so cookie auth and the CSRF header rule (week-1 DECISIONS #26-27) work with no Static Web Apps Standard plan. The outbox worker runs inside it as a hosted service, SignalR stays in-process. The image is built by `src/api/Dockerfile` (Angular build + CSP hash check + API publish with ReadyToRun) and pushed to GitHub Container Registry by the `deploy-preview` job.

1. **Database**: Azure Database for PostgreSQL Flexible Server 17, **Burstable B1MS** (free 12 months), 32 GB storage, automated backups on (7 days), SSL required. Database `pm`, an app login.
2. **Log Analytics** workspace for the Container Apps environment with a **daily cap of 0.1 GB**.
3. **Container Apps environment** (Consumption only) and **one app**: ingress external, target port 8080, **min 0 / max 1 replica** (max 1 keeps in-process SignalR and the per-replica rate limit correct). Registry: `ghcr.io` with a GitHub token that has `read:packages` (stored as a Container Apps secret).
   - Liveness `GET /api/health`, readiness `GET /api/health/ready`.
4. **Container Apps secrets** (no Key Vault needed for the beta), referenced as env vars:
   - `ConnectionStrings__Db`
   - `Beta__SignupCodes`
   - `Storage__ConnectionString` (week 4): connection string of the Storage account below. The app creates the `files` container and the CORS rule for `App__BaseUrl` at start-up.
   - `DataProtection__CertificatePfx`: a self-signed certificate as base64 PFX; it encrypts the signing-key ring stored in PostgreSQL (replaces week-2 DECISIONS #37). `DataProtection__CertificatePassword` if the PFX has one. Keep a copy of the PFX offline: losing it signs everyone out and breaks emailed links.
5. **Plain env vars**: `ASPNETCORE_ENVIRONMENT=Production`, `Database__MigrateOnStartup=true`, `Outbox__RunInApi=true`, `App__BaseUrl=https://<app>.azurecontainerapps.io`.
6. **Repo settings**: secret `AZURE_CREDENTIALS`; variables `RESOURCE_GROUP`, `APP_NAME`, `DEPLOY_ENABLED=true`. Then a merge to `main` builds, pushes and deploys.
7. **Seed**: none. The first users arrive by beta code.
8. **Storage account** (week 4, Drive and attachments): StorageV2, Standard LRS, hot tier, same region; public blob access **off** (the app hands out 5-minute SAS links). Its connection string goes in the `Storage__ConnectionString` secret. Pay-as-you-go, a few cents a month at beta size.

Known trade-offs of min 0 replicas: the first request after idle waits for a cold start (ReadyToRun shortens it); while scaled to zero the outbox does not run, so emails and notifications queued by the last request go out when the app next wakes. See week-3 DECISIONS.

### Later: separate worker + Static Web Apps (when traffic needs it)
Kept from week 2: worker as its own container app (`src/worker/Dockerfile`, no ingress, 1 replica, deployed before the API), SPA on Static Web Apps Standard with the API as a linked backend (`public/staticwebapp.config.json` already ships the headers), Azure SignalR Service and a Redis-backed rate limiter for more than one API replica, Key Vault key wrapping for the signing keys. Switch back by turning off `Outbox__RunInApi` and restoring the older `deploy-preview` job (git history, week-2).

## 3. Post-deploy

### Go-live checks (about 30 min with the owner)
- [ ] `/api/health` and `/api/health/ready` return 200 on the app URL; `/` serves the SPA.
- [ ] Sign up with a beta code → the verify email arrives → sign in. Without a code → "Enter the beta invite code".
- [ ] Response headers on the app URL: CSP, HSTS, nosniff. Auth cookie: `Secure; HttpOnly; SameSite=Lax`.
- [ ] The service worker registers (DevTools → Application); no CSP errors in the console.
- [ ] Restart the API: you stay signed in, and an emailed link still works.
- [ ] Run E2E against the preview: `E2E_BASE_URL=<app url> npm run e2e` (needs a test inbox instead of `E2E_MAIL_DIR`, or one manual pass).
- [ ] Lighthouse on Sign in, My Day, Board, Dashboard on the real URL (mobile).
- [ ] Two real devices: iPhone Safari, Android Chrome (390 px screens, bell updates live).
- [ ] Attach an image to a ticket and a PDF in the Drive; both open and download; no CSP errors (week 4).

### Owner actions still open
1. **Email provider (blocker).** An SMTP sender is built in (`SmtpEmailSender`, on when `Email__Smtp__Host` is set); pick a provider and set its settings, see `docs/DEPLOY-AZURE.md` 5.12. Without it, emails only go to the log.
2. **Azure resources and secrets** (updated week 4, $0 shape): a Storage account and the `Storage__ConnectionString` secret (§2 step 8), PostgreSQL B1MS, one Container App (min 0 / max 1), Log Analytics capped at 0.1 GB/day, Container Apps secrets as in §2, a GHCR read token. Add repo secret `AZURE_CREDENTIALS` and variables `RESOURCE_GROUP`, `APP_NAME`, `DEPLOY_ENABLED`.
3. **Approve or decline new packages:** Application Insights (`Azure.Monitor.OpenTelemetry.AspNetCore`), Azure SignalR (`Microsoft.Azure.SignalR`, only needed for more than one API replica), Key Vault key wrapping for signing keys. None are added yet (stack rule 2).
4. **Beta codes**: choose 2–3 codes and put them in `Beta__SignupCodes`.
5. **Review user-facing text** marked `reviewed: false` in `docs/week-2/DECISIONS.md` (#16, #22, #28, #34, #36).
6. **Merge and deploy** each week's PR yourself (Claude never merges or deploys).
7. **GitHub App (week 10, FR-15).** Create it at GitHub → Settings → Developer settings → GitHub Apps → New:
   - Homepage URL: the app URL. **Setup URL** (callback): `https://<app domain>/api/integrations/github/callback`, tick **Redirect on update**. Tick **Request user authorization (OAuth) during installation** (the callback checks the user really has the installation). **Webhook URL**: `https://<app domain>/api/integrations/github/webhook`, with a long random **Webhook secret**.
   - Repository permissions, all **Read-only**: Metadata, Contents, Pull requests, Checks, Commit statuses. Nothing else, no write.
   - Subscribe to events: Push, Create, Delete, Pull request, Pull request review, Check suite, Check run, Status (installation events are always sent).
   - Generate a private key (.pem). Put these in Container Apps secrets / Key Vault (never the repo): `GitHub__AppId`, `GitHub__AppSlug` (the app's URL name), `GitHub__PrivateKey` (PEM; one line with `\n` is fine), `GitHub__WebhookSecret`, `GitHub__ClientId`, `GitHub__ClientSecret`. Optional (tests/GHE only): `GitHub__ApiBase`, `GitHub__WebBase`.
   - Until these are set the Integrations tab says "Not set up on this server yet" and nothing calls GitHub.
8. **Email queue limits (week 10).** `Email__Queue__PerMinute` / `Email__Queue__PerHour` default to 5 / 10. Set them to your provider's real limits.
9. ~~**Allow `pg_trgm` (week 11, search).**~~ **Done 22 Dec 2026** (`azure.extensions = PG_TRGM` on `pmdb177`, no restart needed). Azure PostgreSQL → Server parameters → `azure.extensions` → add `PG_TRGM` → Save (no restart for this parameter; check the portal note). Do it **before** deploying week 11: the `Week11Trigram` migration then creates the extension. Without it the deploy still works, search falls back to prefix matching (no typo search) and the API logs a warning.
10. **Migrations to apply on deploy** (weeks 10 and 11; the API applies them on start when `Database__MigrateOnStartup=true`, else run them by hand): Notifications `Week10EmailQueue`; Tickets `Week10QaAlignments`, `Week10Git`, `Week11SearchViews`; Projects `Week11Trigram`; Comments `Week11Search`; Files `Week11Search`. `Week11SearchViews` adds a generated search column to every ticket row: on a large table expect a short lock.
11. **File size limit (week 11, FR-17.9).** 25 MB now (`Plans.MaxFileBytes`). Decide 25 MB or 100 MB; it is one constant.
12. **Malware scanning (week 11, before the paid launch).** Not built. Decide whether to pay for Defender for Storage malware scanning or ship without it (blocked types, `nosniff` and download-only for non-image/PDF files stay in place).
13. **CSP storage host (week 11).** PDF preview needs the storage host in `frame-src`; it is filled from the same config as `img-src` (`Program.SpaHeaders`). After deploy, open a PDF attachment on desktop and check it shows inline (no CSP error in the console).
14. **Review user-facing text** marked `reviewed: false` in `docs/week-11/DECISIONS.md` and `REPORT.md`.

## 4. Storage

Account `pmfiles61756` (East Asia, StorageV2, Standard LRS, Hot, TLS 1.2, anonymous blob access off). Container `files`, private. CORS and soft delete: `docs/BETA-UPDATE-DEPLOY.md` Step 3.

Environment variables on the Container App:

| Variable | Value | Notes |
|---|---|---|
| `Storage__ConnectionString` | secretref `storagecs` | Key-based connection string (needed to sign SAS links). Without it uploads answer 503. |
| `Storage__Container` | `files` | Optional; `files` is the default. |
| `App__BaseUrl` | `https://<app>.azurecontainerapps.io` | Already set. The app adds a Blob CORS rule for this origin (GET, HEAD, PUT) at start-up. |

The SPA's CSP (`img-src`, `connect-src`) takes the blob host from `Storage__ConnectionString` at start-up (`{storage}` in `staticwebapp.config.json`), so no host name is hard-coded. Without the variable the CSP allows no blob host.

Checks after a deploy that touches files (`BETA-UPDATE-DEPLOY.md` Step 6):
- [ ] A 2 MB image on a ticket shows on the ticket and in Drive → Assets with "Used in"; download works.
- [ ] Over 25 MB and a blocked type are rejected.
- [ ] Org B gets 404 for an org A file link.
- [x] 19 Dec: headers, CSP host, health and unauthenticated file calls checked on the live URL (`BETA-CHECKS-REPORT.md`); signed-in checks wait for a test-account sign-in.
- [ ] Phone camera upload (Android, iPhone): owner.
- [ ] No 503 from Files in the Container App logs; storage cost $0.00: owner.

## 5. Owner tasks from week 7: do last, before the public launch
Everything else can go ahead without these; they are the final steps before the marketing site is public (`docs/week-7/DECISIONS.md`, `REPORT.md`).
- [ ] **Confirm Task 0 defaults** (DECISIONS #1–#3): app under `/app` with 301s, `@angular/ssr` (new build-time dependency), noindex until the brand is real. Before any deploy of week 7.
- [ ] **Brand name and domain**: set `BRAND` and `SITE_URL`; indexing turns on by itself (`INDEXABLE`), then re-run `scripts/shots.mts` for new OG cards.
- [ ] **Billing country** and every legal `[PLACEHOLDER]` in `legal.config.ts` (company, address, registration, contact, log retention).
- [ ] **Legal review** of all six legal pages, then set `LEGAL.reviewed: true` to remove the draft banner.
- [ ] **About page story** (`[PLACEHOLDER]` in `marketing/forms.ts`).
- [ ] **Business plan storage** figure (shows 50 GB "to be raised", `marketing/pricing.ts`).
- [ ] **Analytics**: set `GA4_ID` and `SEARCH_CONSOLE_TOKEN` in `marketing/services.ts`.
- [ ] **Secrets** (user-secrets / Key Vault): `Marketing__OwnerEmail` (contact form recipient), `Admin__Emails` (who sees the Admin inbox).
- [ ] **Review user-facing text** marked `reviewed: false` (features, pricing, legal, week-7 REPORT/DECISIONS).
- [ ] **Launch test pass**: the "Week 7" list in `docs/TEST-PLAN.md` (Rich Results, OG previews, Lighthouse, axe, cross-browser, consent in EU/UK, deployed redirects).
