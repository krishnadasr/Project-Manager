---
description: Show everything a change to a method, service or entity would break, in Angular and .NET
argument-hint: <method, service or entity name>
---
Before anything changes, map the blast radius of `$ARGUMENTS` with the code graph. Change nothing.

1. Use `graphify explain "$ARGUMENTS" --all` for its direct connections. If the name is ambiguous (it often exists in both a `.cs` and a `.ts` file), do every listed match as `<path>::$ARGUMENTS`.
2. Use `graphify affected "<path>::$ARGUMENTS"` for everything that depends on it, indirectly too, on each side.
3. If it is a DTO or entity, also find the twin with the same name on the other side of the HTTP call, and the EF migration and model snapshot nodes.
4. Report grouped by backend (endpoints, services, outbox handlers, tests) and frontend (API clients, components, specs), with file:line from the graph. Flag tenant (OrgId) and permission code separately.
