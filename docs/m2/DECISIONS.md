# Milestone 2 test pass: decisions

reviewed: false

| # | What | Why | How to undo / later |
|---|---|---|---|
| 1 | Push rule for `m2-test` added to `settings.json` (`git push origin m2-test`, `-u`). | Task asked for the branch and its push rule. | Remove the two lines. |
| 2 | Test host client no longer follows redirects (`TestApp.Client`: `AllowAutoRedirect = false`). | Signed file links answer 302 to blob storage; following them hid the real status and made a Viewer GET look like 404. Every existing test still passes. | Set it back to `true`. |
| 3 | **Fix:** dev proxy forwards WebSockets (`proxy.conf.json` `ws: true`). | The live bell in the E2E beta flow fell back to no updates because SignalR couldn't upgrade through `ng serve`. Dev only; production is same-origin. | Remove `ws`. |
| 4 | Launch configs `api-e2e` (port 5080, outbox in the API, mail drop folder, high auth rate limit, `App:BaseUrl` 4300) and `web-e2e` (port 4300) in `.claude/launch.json`. | E2E needs its own servers next to another session's 4200; the storage CORS rule follows `App:BaseUrl`. | Delete the two entries. |
| 5 | **Fix (data):** custom fields are now deleted with their project (`ProjectEndpoints` delete-for-good). | The new cascade test found one orphan row per field after a project was deleted for good. | Revert the one line. |
| 6 | **Fix (a11y, design-visible):** badge text is 75% tone + 25% ink (`_ui.scss .badge`). | axe: green "Active" badge on its own tint was 4.0:1 in light (needs 4.5:1). Slightly darker text in light, slightly lighter in dark; colours still come from tokens. Owner to compare with the canvas. | Restore `color: var(--tc, var(--mut))`. |
| 7 | **Fix (a11y):** burndown SVG is a named `group`; each day point is a named `img` (was `aria-label` on plain `rect` inside `role="img"`, which screen readers drop). Weekday chips use `title` instead of an `aria-label` that didn't match the visible "Mon". | axe serious: `aria-prohibited-attr`, `label-content-name-mismatch`. | Revert `burndown.ts`, `project-settings.ts`. |
| 8 | Custom fields: a *required* field that doesn't apply to the ticket type is not demanded, but a *value sent* for a field that doesn't apply is refused (400), not silently ignored as TEST-PLAN worded it. | Tests follow the code; refusing is safer than dropping data the user typed. | **later**: owner decides if the API should ignore instead. |
| 9 | Notifications that point at tickets of a deleted project are kept (they open a 404). | Found by the cascade test; not data from another org, no leak. | **later**: delete them on `ProjectDeleted`. |
| 10 | Storage usage counts uploads that were never confirmed until the 24 h cleanup removes them. | By design (stops quota races); found while testing the quota. | **later**: show "pending" separately if users notice. |
| 11 | 40 MP thumbnail limit kept (week-5 #23). Two 40 MP PNGs confirmed at once in the local API peaked at 375 MB working set (base 174 MB), both thumbnails written. | Under 0.5 GiB, so no need to lower to 24 MP. Measured on the Windows Debug host, not inside a 0.5 GiB container (building the image would pull base images). | Owner: run once in the container after the next image build. |
| 12 | Identity token expiry (verify 24 h, reset 30 min) is asserted through the configured lifespans, not by waiting. | Identity's clock can't be moved in the test host. | — |
| 13 | Firefox E2E project added to `playwright.config.ts` but not run: Playwright needs browser build `firefox-1589`, not installed. Lighthouse isn't installed either. | Both are downloads, which need the owner's OK. | Owner: `npx playwright install firefox`; Lighthouse after deploy. |
