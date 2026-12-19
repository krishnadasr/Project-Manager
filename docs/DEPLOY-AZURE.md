# Azure deployment: what was set up and how to run it

reviewed: false

First deployed 19 Dec 2026 from `main` (weeks 1–3: accounts, orgs, projects, tickets, board, comments, notifications, My Day, dashboard, sprints, backlog, burndown).
Updated 19 Dec 2026: redeployed from `main` at `b885499` (PR #6, SMTP email sender) and switched real email on through Gmail SMTP.
This file holds **no secrets**. Passwords, tokens and the certificate live only in your password manager, the certificate file and Azure.

---

## 1. What is running

| Thing | Name | Where | Notes |
|---|---|---|---|
| Resource group | `pm-rg` | Central India (only the group's metadata) | Holds everything below |
| PostgreSQL Flexible Server 17 | `pmdb177` | **East Asia** | Burstable **B1MS**, 32 GB, 7-day backups, SSL required, admin user `pmadmin`, database `pm` |
| Firewall rule | `AllowAllAzureServicesAndResourcesWithinAzureIps_…` | on `pmdb177` | Only Azure services can reach the DB (no public IPs) |
| Log Analytics workspace | `pm-logs` | East Asia | Daily cap **0.1 GB** |
| Container Apps environment | `pm-env` | East Asia | Consumption plan |
| Container App | `pm-app` | East Asia | Image from GHCR, port 8080, external ingress, **min 0 / max 1 replica**, 0.5 vCPU / 1 GiB |
| Image | `ghcr.io/krishnadasr/pm-app:<git sha>` | GitHub Container Registry (private) | Built from `src/api/Dockerfile`; live tag = the `main` commit deployed last (`b885499…`) |
| Storage account | `pmfiles61756` | East Asia | StorageV2, Standard LRS, Hot, TLS 1.2, public blob access **off**. Drive and ticket files (container `files`, made by the app). Blob URL `https://pmfiles61756.blob.core.windows.net` |
| Email | Gmail SMTP (`smtp.gmail.com:587`) | Google | Sent from the owner's Gmail address with an app password named `pm-app`; about 500 emails a day |

**App URL:** https://pm-app.lemonhill-603515b8.eastasia.azurecontainerapps.io
**Health:** `/api/health` (alive) and `/api/health/ready` (DB reachable) → `{"status":"ready"}`

### How it fits together
```
Browser ──HTTPS──> Container App pm-app (one container)
                     ├─ serves the Angular SPA from wwwroot (same origin → cookie auth + CSRF work)
                     ├─ serves the API under /api
                     ├─ SignalR hub in-process (live bell)
                     └─ outbox worker as a background service (emails, notifications, burndown)
                           │
                           └──SSL──> PostgreSQL pmdb177 / database pm
```
- On start the app runs EF Core migrations (`Database__MigrateOnStartup=true`), so the tables were created on the first start.
- Sign-in keys (ASP.NET Data Protection) are stored in PostgreSQL and **encrypted with your certificate** (`pm-dataprotection.pfx`).
- With min 0 replicas the app sleeps when idle: the first request after a pause takes about 20–30 s; queued emails/notifications go out when it next wakes.
- Max 1 replica on purpose: SignalR and the rate limiter are in-memory.

### Why East Asia
B1MS PostgreSQL was refused for this subscription in Central India and Southeast Asia (`SkuNotAvailable`) and not offered in South/West India. East Asia worked. The app runs in the same region as the DB.

---

## 2. What happened, step by step

1. Installed Azure CLI (`winget install --exact --id Microsoft.AzureCLI`), `az login`, added the `containerapp` extension.
2. Registered resource providers: `Microsoft.App`, `Microsoft.OperationalInsights`, `Microsoft.DBforPostgreSQL` (the first PostgreSQL create failed with `MissingSubscriptionRegistration`).
3. Created resource group `pm-rg`.
4. Created PostgreSQL `pmdb177` in East Asia (after `SkuNotAvailable` in Central India / Southeast Asia), then database `pm`.
   (Your CLI version uses `-s <server> -n <database>` for `db create`, not `-d`.)
5. Created Log Analytics `pm-logs` with a 0.1 GB/day cap, and the Container Apps environment `pm-env` linked to it.
6. Made a self-signed certificate (`CN=pm-dataprotection`, 5 years), exported it to `%USERPROFILE%\pm-dataprotection.pfx` with a password.
7. Created a GitHub **classic** token `pm-push` (`write:packages`), `docker login ghcr.io`, built the image from `main` and pushed it.
8. Created a GitHub classic token `pm-pull` (`read:packages`) for Azure to pull the image.
9. Created the Container App `pm-app` with secrets and env vars (section 3), then set `App__BaseUrl` to the app URL.
10. Checked `/api/health/ready` → `{"status":"ready"}`.

**Email switched on (same day, after PR #6 merged):**

11. `git switch main; git pull`, built and pushed the image for merge commit `b885499` (PR #6 adds `SmtpEmailSender`), then `az containerapp update --image` to deploy it. Health check returned ready.
12. Turned on 2-Step Verification on the Google account and created a Gmail **app password** `pm-app` (16 letters, spaces removed).
13. Stored it as Container Apps secret `smtppw` and set the `Email__Smtp__*` env vars (section 3). Setting env vars creates a new revision, so the app restarted with email on.
14. Restarted the app (section 5.8) and tested with **Forgot password** on the owner's own account: the email should arrive within a minute (check spam the first time).

**File storage added (same day, for week 4 Drive and attachments):**

15. `az provider register --namespace Microsoft.Storage --wait`. The subscription had never used storage, and `az storage account create` failed with a misleading "SubscriptionNotFound" until the provider was registered.
16. Created storage account `pmfiles61756` (East Asia, Standard LRS, StorageV2, Hot, no public blob access, TLS 1.2).
17. Put its connection string straight into Container Apps secret `storagecs` (never printed) and set `Storage__ConnectionString=secretref:storagecs`, which made a new revision. The image running then has no Files module and ignores it; it is used from the first deploy that includes week 4. On start-up the app creates the `files` container and a CORS rule for `App__BaseUrl` (GET, HEAD, PUT).

How the app decides: when `Email__Smtp__Host` is set it uses `SmtpEmailSender` (built-in .NET SMTP client, port 587 with STARTTLS); when it is empty it falls back to writing emails to the log (`DEV EMAIL to …`), as before.

---

## 3. Configuration in the app

### Secrets (Container Apps secrets, referenced by env vars)
| Secret | Env var | What it is |
|---|---|---|
| `db` | `ConnectionStrings__Db` | `Host=pmdb177.postgres.database.azure.com;Port=5432;Database=pm;Username=pmadmin;Password=…;SSL Mode=Require` |
| `codes` | `Beta__SignupCodes` | Comma-separated beta invite codes needed to create a workspace |
| `dppfx` | `DataProtection__CertificatePfx` | The `.pfx` file as base64 |
| `dppw` | `DataProtection__CertificatePassword` | The `.pfx` password |
| `smtppw` | `Email__Smtp__Password` | Gmail app password `pm-app` |
| `storagecs` | `Storage__ConnectionString` | Connection string of `pmfiles61756` (contains the account key) |
| registry password | — | The `pm-pull` GitHub token (`read:packages`) |

### Plain env vars
| Name | Value |
|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Production` |
| `Database__MigrateOnStartup` | `true` |
| `Outbox__RunInApi` | `true` |
| `App__BaseUrl` | `https://pm-app.lemonhill-603515b8.eastasia.azurecontainerapps.io` (used in email links) |
| `Email__Smtp__Host` | `smtp.gmail.com` |
| `Email__Smtp__Port` | `587` |
| `Email__Smtp__Username` | the owner's Gmail address |
| `Email__Smtp__From` | the same Gmail address (Gmail rewrites any other From) |
| `Email__Smtp__FromName` | sender name shown in inboxes, e.g. `Project Manager` |

### Where each credential lives (keep a copy of each in your password manager)
| Credential | Used for | If lost |
|---|---|---|
| DB admin password (`pmadmin`) | App → DB | Reset it (section 5.3), update secret `db` |
| Certificate `pm-dataprotection.pfx` + its password | Encrypts sign-in keys | Everyone is signed out and emailed links stop working. **Keep an offline copy.** |
| Beta codes | Sign-up | Set new ones (section 5.4) |
| Gmail app password `pm-app` | Sending email | Revoke it at myaccount.google.com/apppasswords, make a new one, `az containerapp secret set … --secrets "smtppw=…"`, restart (5.8). Changing your Google password also revokes it |
| Storage account key (inside secret `storagecs`) | Uploads, downloads and file cleanup | Nothing to keep: get it again from Azure. If it leaks: `az storage account keys renew -g pm-rg -n pmfiles61756 --key primary`, then set `storagecs` again from `az storage account show-connection-string` and restart (5.8). Renewing the key breaks upload/download links already handed out (they last 5 minutes) |
| `pm-pull` token | Azure pulls the image | Make a new one (section 5.5). It expires: check the date on GitHub |
| `pm-push` token | Pushing images by hand | Make a new one. Delete it if CI does all pushes |

---

## 4. Start a terminal session (run first, every new PowerShell window)

Variables live only in the window where you set them. A new tab starts empty, which causes `argument --resource-group/-g: expected one argument`.

```powershell
$RG="pm-rg"; $LOC="eastasia"; $PG="pmdb177"; $LAW="pm-logs"; $CAENV="pm-env"; $APP="pm-app"; $SA="pmfiles61756"; $GH="krishnadasr"
$FQDN="pm-app.lemonhill-603515b8.eastasia.azurecontainerapps.io"
```
Only when a step needs them:
```powershell
$PGPASS = Read-Host "DB password"          # type at the prompt, not inside the quotes
$DPPASS = Read-Host "Certificate password"
$DPPFX  = [Convert]::ToBase64String([IO.File]::ReadAllBytes("$HOME\pm-dataprotection.pfx"))
```
`Read-Host "label"` shows the label, then waits: type or paste the value **after** the prompt appears. Never put a secret inside the quotes.

---

## 5. Everyday commands

### 5.1 Status and health
```powershell
curl.exe -s "https://$FQDN/api/health/ready"
az containerapp show -g $RG -n $APP --query "{status:properties.runningStatus, image:properties.template.containers[0].image, url:properties.configuration.ingress.fqdn}" -o table
az containerapp revision list -g $RG -n $APP --query "[].{name:name, active:properties.active, created:properties.createdTime, health:properties.healthState}" -o table
az postgres flexible-server show -g $RG -n $PG --query "{state:state, sku:sku.name, version:version}" -o table
```

### 5.2 Logs
```powershell
az containerapp logs show -g $RG -n $APP --tail 100             # app output
az containerapp logs show -g $RG -n $APP --follow               # live; Ctrl+C to stop
az containerapp logs show -g $RG -n $APP --type system --tail 50  # start/pull/crash events from Azure
```
**Emails are not sent yet** (no email provider). Verify and invite emails are written to the log. To sign up: register with a beta code, then find the link:
```powershell
az containerapp logs show -g $RG -n $APP --tail 200 | Select-String "http"
```

### 5.3 Change the DB password
```powershell
$PGPASS = Read-Host "New DB password"
az postgres flexible-server update -g $RG -n $PG -p $PGPASS --output none
az containerapp secret set -g $RG -n $APP --secrets "db=Host=$PG.postgres.database.azure.com;Port=5432;Database=pm;Username=pmadmin;Password=$PGPASS;SSL Mode=Require"
az containerapp update -g $RG -n $APP --revision-suffix "pw$(Get-Date -Format MMddHHmm)" --output none   # restart so the app reads the new secret
```
Avoid `;` and `"` in the password (they break the connection string).

### 5.4 Change the beta codes
```powershell
az containerapp secret set -g $RG -n $APP --secrets "codes=NEWCODE1,NEWCODE2"
az containerapp update -g $RG -n $APP --revision-suffix "codes$(Get-Date -Format MMddHHmm)" --output none
```

### 5.5 Replace the GitHub pull token (before it expires)
Make a new classic token with only `read:packages`, then:
```powershell
$GHREAD = Read-Host "pm-pull token"
az containerapp registry set -g $RG -n $APP --server ghcr.io --username $GH --password $GHREAD
```
Test any token first (expect `200`):
```powershell
curl.exe -s -o NUL -w "%{http_code}`n" -H "Authorization: token $GHREAD" https://api.github.com/user
```

### 5.6 Deploy a new version by hand
```powershell
git switch main; git pull --ff-only
$IMG = "ghcr.io/krishnadasr/pm-app:$(git rev-parse HEAD)"
docker login ghcr.io -u $GH                     # paste the pm-push token at "Password:"
docker build -f src/api/Dockerfile -t $IMG .
docker push $IMG
az containerapp update -g $RG -n $APP --image $IMG --output none
curl.exe -s "https://$FQDN/api/health/ready"
```
Migrations run on start. A failed migration stops the new revision; the old one keeps serving until you fix it.

### 5.7 Roll back
```powershell
az containerapp revision list -g $RG -n $APP --query "[].{name:name, image:properties.template.containers[0].image}" -o table
az containerapp update -g $RG -n $APP --image ghcr.io/krishnadasr/pm-app:<older sha> --output none
```
A rollback does not undo database migrations. Restore a backup (5.10) if a migration broke data.

### 5.8 Restart
```powershell
$REV = az containerapp show -g $RG -n $APP --query properties.latestRevisionName -o tsv
az containerapp revision restart -g $RG -n $APP --revision $REV
```

### 5.9 Connect to the database yourself
The firewall only allows Azure. Add your IP for the session, then remove it:
```powershell
$MYIP = (curl.exe -s https://api.ipify.org)
az postgres flexible-server firewall-rule create -g $RG --server-name $PG --name my-ip --start-ip-address $MYIP --end-ip-address $MYIP
# connect with psql, pgAdmin or DBeaver: host pmdb177.postgres.database.azure.com, db pm, user pmadmin, SSL required
az postgres flexible-server firewall-rule delete -g $RG --server-name $PG --name my-ip --yes
```
Each module has its own schema (`accounts`, `orgs`, `projects`, `tickets`, …); the `postgres` database and the `public` schema are empty. The portal shows database names only, no tables or rows.

Without adding your IP: open **Cloud Shell** (`>_` in the portal's top bar, Bash, "No storage account required") and run `psql "host=pmdb177.postgres.database.azure.com port=5432 dbname=pm user=pmadmin sslmode=require"`. Cloud Shell runs inside Azure, so the existing "Azure services" rule lets it in.

Read only: editing rows by hand skips the app's checks, including keeping each org's data separate.

### 5.10 Backups and restore
Automatic daily backups, kept 7 days. Restore creates a **new** server at a point in time:
```powershell
az postgres flexible-server restore -g $RG -n pmdb177-restore --source-server $PG --restore-time "2026-12-20T10:00:00Z"
```
Then point secret `db` at the new host (5.3 commands with the new server name).

### 5.11 Save money when not testing
```powershell
az postgres flexible-server stop -g $RG -n $PG      # Azure starts it again by itself after 7 days
az postgres flexible-server start -g $RG -n $PG
```
The app already costs nothing while idle (min 0 replicas). Add a **budget alert** in the portal: Cost Management → Budgets.

### 5.12 Turn on real email (SMTP)
The app sends through any SMTP provider once `Email__Smtp__Host` is set; without it, emails only go to the log. Live since 19 Dec 2026 (image from `main` at `b885499` or later). The commands below are also how to change provider or password later.

Simplest provider for the beta: **Gmail with an app password** (about 500 emails a day, sent from your Gmail address).
1. Google account → Security → turn on 2-Step Verification → **App passwords** → create one named `pm-app`. Copy the 16-letter password (no spaces).
2. Set it in Azure:
```powershell
$SMTPPASS = Read-Host "SMTP app password"
az containerapp secret set -g $RG -n $APP --secrets "smtppw=$SMTPPASS"
az containerapp update -g $RG -n $APP --set-env-vars Email__Smtp__Host=smtp.gmail.com Email__Smtp__Port=587 Email__Smtp__Username=YOUR@gmail.com Email__Smtp__From=YOUR@gmail.com "Email__Smtp__FromName=Project Manager" Email__Smtp__Password=secretref:smtppw --output none
```
3. Test: sign up a new user or use "Forgot password" on yourself, and check the inbox (and spam).

Other providers work the same way; change Host, Username, From. Examples: Brevo `smtp-relay.brevo.com` (free 300/day, verify the sender first), Postmark `smtp.postmarkapp.com`. Use port **587** (STARTTLS); port 465 is not supported by the built-in client.
Turn email off again: `az containerapp update -g $RG -n $APP --remove-env-vars Email__Smtp__Host --output none`.
If sending fails, the error is in the app log (5.2); a sign-up whose email fails returns an error to the user, so test right after switching it on.

---

## 6. Automatic deploys from GitHub

### How it works
`.github/workflows/ci.yml`, job `deploy-preview`:
```
merge a PR into main (or push to main)
  → CI jobs "backend" and "web" run (build, lint, tests)
  → only if both pass AND variable DEPLOY_ENABLED = true:
      build the image (src/api/Dockerfile) → push ghcr.io/krishnadasr/pm-app:<commit sha>   (repo's GITHUB_TOKEN)
      azure/login with secret AZURE_CREDENTIALS
      az containerapp update -n $APP_NAME -g $RESOURCE_GROUP --image <that tag>
  → new revision starts, runs DB migrations, takes traffic once healthy
```
- Pushes to other branches and PRs only run the checks. Only `main` deploys.
- Secrets and settings in Azure (DB, email, beta codes, certificate) are not touched; only the image changes.
- Every deploy is visible in GitHub → **Actions** → run → job `deploy-preview`, and in Azure as a new revision (5.1).

### What is set up (19 Dec 2026)
| Piece | Value | Done |
|---|---|---|
| Repo secret `AZURE_CREDENTIALS` | Login of service principal `pm-deploy`, role **Contributor** on `pm-rg` only | ✅ |
| Repo variable `RESOURCE_GROUP` | `pm-rg` | ✅ |
| Repo variable `APP_NAME` | `pm-app` | ✅ |
| Repo variable `DEPLOY_ENABLED` | `true` | ✅ |
| Package `pm-app` → Manage Actions access → `Project-Manager` = **Write** | lets the workflow push images | ⬜ do on GitHub |
| First automatic deploy run | — | ⬜ |

Commands used:
```powershell
az ad sp create-for-rbac --name pm-deploy --role contributor --scopes (az group show -n pm-rg --query id -o tsv) --json-auth | gh secret set AZURE_CREDENTIALS
gh variable set RESOURCE_GROUP --body pm-rg; gh variable set APP_NAME --body pm-app; gh variable set DEPLOY_ENABLED --body true
```
The service principal's credentials go straight from `az` into the GitHub secret and are never shown. (`--json-auth` prints a deprecation warning about `--sdk-auth`; it still works.)

Package access (needed because the first image was pushed from your PC): GitHub → avatar → **Your profile** → **Packages** → `pm-app` → **Package settings** → **Manage Actions access** → **Add repository** → `Project-Manager` → **Write**.

### Daily use
Work on a branch → open a PR → CI checks run → merge into `main` → it deploys by itself (about 5–8 minutes). Then:
```powershell
gh run list --branch main --limit 3                    # did the last main run pass?
gh run watch                                           # follow a run that is in progress
az containerapp show -g pm-rg -n pm-app --query "properties.template.containers[0].image" -o tsv   # tag = last main commit
curl.exe -s "https://pm-app.lemonhill-603515b8.eastasia.azurecontainerapps.io/api/health/ready"
```

### Deploy now without a new commit
Re-run the latest `main` run (put the real number from the list, no `< >`):
```powershell
gh run list --branch main --limit 1
gh run rerun 50460771543
```
If `deploy-preview` shows as *skipped* on a re-run, the run kept the old variable values; the next merge into `main` deploys.

### Control
| Want | Do |
|---|---|
| Pause auto-deploys | `gh variable set DEPLOY_ENABLED --body false` (back on: `true`) |
| Approve each deploy by hand | Repo **Settings → Environments → `preview`** → **Required reviewers** → add yourself; approve in Actions when a run waits |
| Roll back a bad deploy | Section 5.7 (point the app at an older tag). Migrations are not undone |
| Deploy by hand anyway | Section 5.6 still works |

### When it fails
| Failing step | Likely cause | Fix |
|---|---|---|
| `backend` or `web` | A test, lint or build broke | Fix on a branch, merge again; nothing was deployed |
| Build and push → `denied` / `403` | Package Actions access missing | Add `Project-Manager` with **Write** (above) |
| `azure/login` | Secret missing or the principal's password expired (1 year by default) | Run the `az ad sp create-for-rbac …` line again (it resets the password and updates the secret) |
| `az containerapp update` → authorization error | Principal has no rights on `pm-rg` | Re-run the same line (it re-creates the role assignment) |
| Deploy job green but app broken | New code or migration failed on start | `az containerapp logs show -g pm-rg -n pm-app --type system --tail 50`; roll back (5.7) |

### Renewals
- `pm-deploy` password: expires about **19 Dec 2027**. Renew with the `az ad sp create-for-rbac …` line above.
- `pm-pull` token (Azure pulls images with it): check its expiry on GitHub; renew with 5.5.

---

## 7. Troubleshooting (seen during setup)

| Error | Cause | Fix |
|---|---|---|
| `az : The term 'az' is not recognized` | Azure CLI missing | `winget install --exact --id Microsoft.AzureCLI`, open a new window |
| `argument --resource-group/-g: expected one argument` | New terminal, variables empty | Run section 4 again |
| `MissingSubscriptionRegistration … Microsoft.DBforPostgreSQL` | Provider not registered | `az provider register -n Microsoft.DBforPostgreSQL --wait` |
| `SkuNotAvailable` | B1MS blocked for this subscription in that region | Use another region (East Asia worked) or ask for region access in Help + support → quotas |
| `InvalidResourceLocation … already exists in location` | Failed create left the name behind | Use a new server name |
| `the following arguments are required: --name/-n` | Newer CLI changed flags | Run the command with `--help` |
| `docker login … denied: denied` | Account password used instead of a classic `ghp_` token, or the token was regenerated | Test the token with the `curl.exe … api.github.com/user` check (expect `200`) |
| App won't start / 503 | Bad secret or DB unreachable | `az containerapp logs show … --type system` and the app logs |
| First request slow | Scaled to zero | Normal; 20–30 s |

---

## 8. Open items

- [ ] **Delete the leftover empty server** from the failed attempt (holds no data; can't be undone):
  `az postgres flexible-server delete -g pm-rg -n pmdb4025 --yes` (check first with `az postgres flexible-server show -g pm-rg -n pmdb4025`).
- [x] **Email**: PR #6 merged and deployed, Gmail SMTP switched on (section 2, steps 11–14).
- [ ] Confirm a real sign-up gets its verify email (not only Forgot password), and that emails don't land in spam for other people. If they do, move to a provider with your own domain (Brevo, Postmark) once a brand domain exists.
- [ ] Email subjects still say `[BRAND]` until a brand name is chosen (`Brand.cs`).
- [ ] **Change your GitHub account password** (it was typed in plain text in a terminal) and delete unused tokens (`ghp_SVqE…` if replaced).
- [ ] Rotate the DB and certificate passwords if they were ever pasted anywhere (5.3; for the certificate, a new `.pfx` signs everyone out once).
- [ ] Liveness/readiness probes on `/api/health` and `/api/health/ready` (not set by the CLI create; Azure uses a default TCP probe).
- [ ] Auto-deploys: secret + variables set; add package Actions access and check the first run (section 6).
- [ ] Renew the `pm-deploy` login before ~19 Dec 2027 (section 6, Renewals).
- [ ] Go-live checks in `docs/LAUNCH-CHECKLIST.md` (headers, cookies, restart keeps you signed in, Lighthouse, real phones).
- [ ] Budget alert in Cost Management.

## 9. Remove everything (only if you want to start over)
Deletes the app, database **and all its data and backups**. Cannot be undone.
```powershell
az group delete -n pm-rg --yes
```
