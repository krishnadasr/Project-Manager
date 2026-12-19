# Ship Weeks 3 + 4 to the live beta
Phase 5 Deploy (update) · About 45 min · Claude Code steps = [CC], owner steps = [OWNER]

The beta is already live (owner, 19 Dec). The Week 3 and 4 reports still say "Not deployed" because Claude Code did not see that deploy. This update brings the live app up to Week 4 (sprints, backlog, burndown, attachments, Drive).

## Step 0 [CC]: Fixes before shipping (branch `beta-update`, one small PR)
- **DECISIONS #12 → follow FR-17.8:** Team Lead and Project Manager can delete any file and manage folders in the Drive. Developer and Tester can upload and edit only their own files. Viewer can view and download only. The requirements doc wins over the Week 4 plan, which was wrong here. Update `FileAccessTests`/`DriveTests` for a Team Lead delete (main case) and a Developer deleting another person's file → 403 (edge case).
- **CSP:** `connect-src` (and `img-src` for thumbnails) must allow `https://<storage-account>.blob.core.windows.net`. Read the storage host from config, never a hard-coded name. The CSP check must pass.
- **LAUNCH-CHECKLIST.md:** mark the beta as live (19 Dec) and move the remaining items under "Post-deploy". Add section "Storage" (below).
- Fast checks plus the changed test files plus `Smoke.Security`. Push the branch and open a PR.

## Step 1 [OWNER]: Find what is live now
- Container App → Revisions: note the image tag/commit that is running. Tell Claude Code, so the report can say which weeks were already live.
- PostgreSQL: note the current time. This is your point-in-time restore point if the new migrations go wrong (backups are on).

## Step 2 [OWNER]: Merge
- Merge the PRs into `main` in this order: Week 3 → Week 4 → `beta-update`. Resolve conflicts in the PR, not on `main`.

## Step 3 [OWNER]: Storage account (Azure portal)
1. Create the storage account in the **same resource group and region**:
   - Standard performance, **LRS** redundancy, **Hot** tier.
   - The free 5 GB for 12 months applies to LRS hot block blobs.
2. Security:
   - **Allow Blob anonymous access: Disabled**
   - Minimum TLS 1.2
   - Secure transfer required
3. Create a container named `files`, **Private** access.
4. **CORS** (Blob service), one rule. Direct browser uploads fail without it.
   - Allowed origins: `https://<your-beta-url>` (exact, no `*`)
   - Methods: `PUT, GET, HEAD, OPTIONS`
   - Allowed headers: `x-ms-blob-type, x-ms-version, content-type, x-ms-meta-*`
   - Exposed headers: `ETag`
   - Max age: 3600
5. Data protection: blob **soft delete 7 days**. Leave versioning off ($0).
6. Lifecycle (optional): none needed. The app's own 24 h and 30-day cleanup handles it.
7. Access keys → copy the **connection string** for key1.

## Step 4 [OWNER]: Secret + config on the Container App
- Secrets: add `storage-connection-string` = the connection string.
- Environment variables:
  - `Storage__ConnectionString` → secretref `storage-connection-string`
  - plus the container/host names Claude Code lists in LAUNCH-CHECKLIST "Storage", e.g. `Storage__Container=files`
- Never paste the key into GitHub, chat or the repo.
- Rotate it once after the beta, and whenever it was exposed.

## Step 5 [OWNER]: Deploy
- Run the GitHub deploy job from `main`, or deploy the new GHCR image tag as a new revision.
- Migrations run on start. Keep **max replicas = 1**, so only one copy migrates.
- Wait for the revision to become healthy. If it fails, switch traffic back to the previous revision (that is the instant rollback), then restore the DB to the Step 1 time only if migrations broke data.

## Step 6 [CC + OWNER]: Re-run the checks
- Run `docs/BETA-POST-DEPLOY-CHECKS.md` section 1 again [CC].
- Add these storage checks on the live URL:
  - **[CC]** Upload a 2 MB image to a ticket. It shows on the ticket and in Drive → Assets with "Used in". Download works.
  - **[CC]** Upload over the 25 MB limit → rejected. Try a blocked type → rejected.
  - **[CC]** Org B user cannot get a link for org A's file (404).
  - **[OWNER]** Phone camera upload on Android and iPhone.
  - **[OWNER]** Container App logs show no 503 from Files.
- **[OWNER]** Cost analysis shows the storage account at $0.00.

## Step 7 [OWNER]: Tell the beta teams
- A short note: sprints and backlog, file attachments and Project Drive are now live. Say where to send feedback.

## Prompt to start Claude Code
> Read CLAUDE.md and docs/BETA-UPDATE-DEPLOY.md. Do Step 0 on branch `beta-update` (Team Lead delete per FR-17.8, CSP for the blob host from config, LAUNCH-CHECKLIST update with a Storage section listing every env var). Run fast checks + changed tests + Smoke.Security, push and open one PR. After I say the update is deployed, run the [CC] checks in Step 6 against <BETA_URL> and write docs/BETA-CHECKS-REPORT.md.
