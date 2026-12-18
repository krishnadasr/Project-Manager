---
description: Trace a feature or endpoint from Angular to .NET and EF Core through the graph, checking the contract
argument-hint: <feature or endpoint name>
---
Trace `$ARGUMENTS` end to end with the code graph (`graphify-out/`), not grep.

1. Use `graphify query "$ARGUMENTS" --budget 2500` to find the Angular component, its feature API client (`*.api.ts` / `core/api/work.ts`) and the matching `<Module>/Endpoints/*Endpoints.cs` method.
2. The graph has no edge for the HTTP call. Cross it through DTOs that have the same name on both sides: compare `<file>.api.ts::<Name>` with `<file>.cs::<Name>` using `graphify explain` (if a name comes back ambiguous, add the file the error lists in front of it).
3. Continue on the .NET side with `graphify path` from the endpoint to the `Application` interface/service and the EF Core entity and `*DbContext`.
4. Report: DTO property mismatches (name, type, missing fields), nullability bugs (optional in TS but required in C#, or the reverse), and missing error handling (ProblemDetails not handled through `problem()`, no OrgId filter, no server-side permission check).

Open a source file only once the graph has pointed to the exact node. Don't read unrelated files. If the graph looks stale (built from an older commit than `git rev-parse HEAD`), run `graphify update .` first.
