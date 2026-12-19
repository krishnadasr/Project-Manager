# Beta checks report (19 Dec 2026)

reviewed: false

Live URL: https://pm-app.lemonhill-603515b8.eastasia.azurecontainerapps.io (weeks 3–5 deployed by the owner). Checks only; nothing in Azure or production data was changed.

## Run by Claude (no sign-in needed)

| Check | Result |
|---|---|
| `GET /` | 200 |
| `http://` → `https://` | 301 to https |
| `Strict-Transport-Security` | `max-age=31536000; includeSubDomains` |
| `X-Content-Type-Options` | `nosniff` |
| `Referrer-Policy` | `strict-origin-when-cross-origin` |
| CSP `img-src` / `connect-src` | exactly `https://pmfiles61756.blob.core.windows.net` (no wildcard): week-5 #4 works in the cloud |
| `/api/health/ready` | 200 `{"status":"ready"}` |
| File link without sign-in | 401 ProblemDetails, no stack trace |
| Unknown API route | 404 ProblemDetails, no stack trace |
| `/api/org/storage` without sign-in | 401 |
| `ngsw-worker.js`, `ngsw.json`, `manifest.webmanifest` | 200 |

Note: in Claude's built-in browser the service worker failed to register ("unknown error when fetching the script") although the file is served with 200 and `text/javascript`. This is likely the embedded browser; please check "Install app" on a phone (section 1.6).

## Not run: needs a sign-in on the live app

Claude may not type passwords into a production site. To finish these, sign in to a `+beta-test` account in the built-in browser pane (then a second one in another org), and Claude runs:
- [ ] 2 MB image on a ticket → on the ticket and in Drive → Assets with "Used in"; download works; thumbnail loads.
- [ ] Over 25 MB → rejected; blocked type (.svg, .exe) → rejected.
- [ ] Org B user → 404 for an org A file link.

## Owner
- [ ] Phone camera upload (Android, iPhone).
- [ ] Container App logs: no 503 from Files.
- [ ] Cost analysis: storage account $0.00.

## Should fix
None found in the checks above.
