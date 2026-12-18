---
description: Build a new feature by copying existing endpoint and component patterns found through the graph
argument-hint: <feature to build>
---
Build `$ARGUMENTS` following the patterns this repo already uses.

1. Check the current `docs/week-N/PLAN.md`. If `$ARGUMENTS` is not listed, stop: add it to `docs/week-N/DECISIONS.md` as "later" and tell me (CLAUDE.md rule 1).
2. Use `graphify query "<closest existing feature>" --budget 2500` to find one existing endpoint (minimal API in `<Module>/Endpoints`, request records, `Application` interface, entity + `*DbContext` with the OrgId filter) and one Angular standalone component, its `*.api.ts` client and its route.
3. Copy those patterns: same layering, ProblemDetails errors, server-side permission check, signals + OnPush, tokens only (no raw hex), light/dark and 390 px.
4. Follow the Definition of done and Testing rules in CLAUDE.md, then run `graphify update .` so the graph includes the new code.
