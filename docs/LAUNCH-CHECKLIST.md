# Launch checklist: private beta v0.1 (31 Dec 2026)

Status on 19 Dec: the code is ready to deploy. **Nothing has been deployed.** The deploy waits for the owner's "go" and for the owner actions below.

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

## 2. Deploy runbook (Task 6). Prepared, NOT run

Order matters: **worker → API (migrates) → SPA.** The `deploy-preview` job in `.github/workflows/ci.yml` already runs in this order. It runs only from `main` with repo variable `DEPLOY_ENABLED=true`.

1. **Database**: Azure Database for PostgreSQL Flexible Server 17. Database `pm`, an app login, SSL required.
2. **Key Vault secrets**, referenced as Container Apps secrets / env:
   - `ConnectionStrings__Db` (API + worker)
   - `Beta__SignupCodes`: comma-separated beta codes (API)
   - `App__BaseUrl`: the public SPA URL, used in email links (API + worker)
3. **API container app**: ingress external, target port 8080, **1 replica (min = max = 1) for the beta** (SignalR without Azure SignalR Service needs a single instance or sticky sessions). Env: `Database__MigrateOnStartup=true`, `ASPNETCORE_ENVIRONMENT=Production`.
   - Liveness probe: `GET /api/health`
   - Readiness probe: `GET /api/health/ready` (checks the DB)
4. **Worker container app**: no ingress, 1 replica, same DB secret.
5. **SPA**: Static Web Apps **Standard** with the API container app as a **linked backend**, so `/api` stays on the same origin. Cookie auth and the CSRF rule need one origin (Week 1 DECISIONS #27). `staticwebapp.config.json` ships in the build (fallback, cache and security headers).
6. **HTTPS**: SWA and Container Apps provide certificates; custom domain later, once the brand is chosen.
7. **Seed**: none. The first users arrive by beta code.

### After deploy (go-live check, about 30 min with the owner, 30 Dec)
- [ ] `/api/health` and `/api/health/ready` return 200 through the SWA domain.
- [ ] Sign up with a beta code → the verify email arrives → sign in. Without a code → "Enter the beta invite code".
- [ ] Response headers on the SWA domain: CSP, HSTS, nosniff. Auth cookie: `Secure; HttpOnly; SameSite=Lax`.
- [ ] The service worker registers (DevTools → Application); no CSP errors in the console.
- [ ] Restart the API: you stay signed in, and an emailed link still works.
- [ ] Run E2E against the preview: `E2E_BASE_URL=<swa url> npm run e2e` (needs a test inbox instead of `E2E_MAIL_DIR`, or one manual pass).
- [ ] Lighthouse on Sign in, My Day, Board, Dashboard on the real URL (mobile).
- [ ] Two real devices: iPhone Safari, Android Chrome (390 px screens, bell updates live).

## 3. Owner actions (blocking go-live)
1. **Email provider (blocker).** The only email sender today writes to the log. Without a provider, nobody can verify their email or get invites. Pick one (Azure Communication Services or Postmark) and add its key to Key Vault. Wiring it in is about half a day once chosen.
2. **Azure resources and secrets** (PostgreSQL, Container Apps env + ACR, SWA Standard + linked backend, Key Vault). Add repo secrets `AZURE_CREDENTIALS` and `AZURE_STATIC_WEB_APPS_API_TOKEN`, and variables `ACR_NAME`, `RESOURCE_GROUP`, `API_APP`, `WORKER_APP`, `DEPLOY_ENABLED`.
3. **Approve or decline new packages:** Application Insights (`Azure.Monitor.OpenTelemetry.AspNetCore`), Azure SignalR (`Microsoft.Azure.SignalR`, only needed for more than one API replica), Key Vault key wrapping for signing keys. None are added yet (stack rule 2).
4. **Beta codes**: choose 2–3 codes and put them in `Beta__SignupCodes`.
5. **Review user-facing text** marked `reviewed: false` in `docs/week-2/DECISIONS.md` (#16, #22, #28, #34, #36).
6. **Merge**: review the `week-2` PR and merge it to `main` yourself (that is what triggers the preview deploy).
7. Say **"go"**. Claude does not deploy until then.
