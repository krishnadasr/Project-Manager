# Test plan: deferred to milestone passes

During the week only the main case and one edge case per feature run (see CLAUDE.md Testing rules). Everything below runs at the milestone (29 Dec for v0.1).

## Week 1 · Task 1 Foundations

### Tenant filter and write guard (backend)
- Covered weekly: org A can't read org B's data; org A can't write into org B; no tenant sees nothing and can't write (`Smoke.Security`).
- Update or delete of an entity whose `OrgId` was changed in memory → blocked.
- Raw SQL / `FromSql` paths still apply the filter (or are reviewed by hand).
- `IgnoreQueryFilters()` is never used outside admin/system code (grep check).
- Every new module's DbContext inherits `ModuleDbContext` (architecture test).
- The filter still applies with two modules and two schemas in one request.

### Outbox
- Covered weekly: the message commits with the change; a rollback leaves no message; the processor marks messages processed once.
- Two workers at once never process the same message (`SKIP LOCKED`).
- The worker starts before the migrations ran: it logs an error and recovers on the next poll (seen manually 18 Dec).
- A large backlog drains in batches of 50 without holding long locks.
- Payload JSON round-trips for every event type.

### Frontend shell and tokens
- Pre-paint: no light flash when dark is saved; no flash when the OS is dark and nothing is saved.
- Glass at 0, 60 and 100 for cards and buttons: matches the canvas at the defaults; fully solid at 0.
- `prefers-reduced-transparency` forces glass to 0 in both themes.
- Theme toggle stays in sync across two open tabs (storage event: not built yet).
- Keyboard: skip link, nav order, visible focus on every control, menu arrow keys, dialog focus trap and focus return, Escape closes overlays.
- Screen reader: toasts are announced; icon buttons have labels; `aria-current` on the active nav item.
- 390 px: every placeholder route; tab bar safe-area inset on iOS; no horizontal scroll.
- PWA: installable, offline shell loads, a service worker update is picked up.
- Performance: initial JS < 250 KB gzip (80 KB on 18 Dec); LCP < 2.5 s on 4G (Lighthouse).
- Cross-browser: Safari backdrop-filter, Firefox `color-mix` / `mask-composite`.
