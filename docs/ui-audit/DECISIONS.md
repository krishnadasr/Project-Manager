# UI audit decisions (25 Dec 2026)

reviewed: false

| # | What | Why | How to undo |
|---|---|---|---|
| 1 | A ticket created on a board that shows a sprint is added to that sprint (`sprintId` in a second call after the create). Epics are not. | The board filters on the sprint, so the new ticket was invisible. | `create-ticket.ts`, and `TicketsApi.board` (see 16). |
| 2 | Without the right to plan sprints the ticket stays in the backlog, and the toast says so. | The server rule stays: only Team Leads and Project Managers plan sprints. | Same place. |
| 3 | `TicketsApi.created` counts new tickets. Board, backlog, My Day and dashboard reload when it changes. | One signal instead of a callback per page. | Remove the signal and the line in the four `effect()`s. |
| 4 | `GET /api/people/{id}` has no org permission filter any more. It checks inside: your own profile always, others only with `org.members.view`. Tested in `Smoke.Security` (`RoleAccessTests`). | Guests need their own profile. | Put `.RequireOrgPermission(OrgMembersView)` back. |
| 5 | A save on a row that was deleted meanwhile answers **409** with a clear title, for the whole API (`Program.cs`). | It was a 500 on every such race, not only checklists. | Remove `StatusCodeSelector` and the title. |
| 6 | New `GET /api/projects/templates` (permission: create projects). | The page had its own, wrong list of statuses. | `WorkflowTemplateEndpoints.cs`. |
| 7 | The two-factor setup page writes its new key without changing the security stamp. | A new stamp ends every other session. Confirming the code still changes it. | `AccountSecurityEndpoints.Setup`. |
| 8 | The org name in the side menu is plain text, not a button. | It did nothing. The org switcher is "later" (week 1, #32). | `shell.html`, when the switcher is built. |
| 9 | `ask()` in `ask-dialog.ts` replaces the browser's `confirm()` and `prompt()`. | They ignore theme and design. | n/a |
| 10 | Dates in calendar, timeline and search are always `en-GB`. | The rest of the app already is. A US browser mixed both. | Pass `undefined` again. |
| 11 | Burn-down and burn-up are at most 760 px wide. | Their text scales with the width. | `:host` in `burndown.ts`, `burnup.ts`. |
| 12 | `coming-soon.ts` is deleted. `not-found.ts` takes over the unknown address. | Its last use was the "never" page. | Git. |
| 13 | Three end-to-end tests changed. A new owner lands on `/welcome` (setup steps, FR-13.2), and one text search is limited to its own box. No check was removed or weakened. | They still expected the page from before week 13. | Git. |
| 14 | **Owner's decision.** Board filters: Status, Type, Priority, Label, Field, Milestone, Due, Blocked only, Has open PR and Swimlanes are in a panel under a "Filters" button. The count leaves out swimlanes, because they hide nothing. The canvas shows one row with fewer filters. | Three rows of filters on a laptop, about seven on a phone. | `project-board.html`: move the fields back into `.filters`. |
| 15 | **Owner's decision.** The side menu shows icons only from 768 to 1023 px. CSS only, no saved setting. The canvas has no tablet board. | The menu took almost a third of the screen. | The tablet block in `shell.scss`. |
| 16 | **Owner's decision.** One "New ticket" button on the board, as on the canvas. The board tells the top bar which project and sprint it shows (`TicketsApi.board`), and clears it when it closes. | Two buttons for the same thing. Without the signal, new tickets would go to the backlog again. | Put the button back in `project-board.html`. |
| 17 | **Owner's decision.** Archive is a section at the bottom of General. The canvas has a separate Archive page. | The tab stood alone on a second row. | `project-settings.ts`: add the tab and its `@case` back. |

## New texts for you to approve
- "Filters", "More filters" (screen readers only) and "Clear these filters" on the board.
- "KEY created in the backlog. A Team Lead or Project Manager can add it to the sprint."
- "Someone else just changed or deleted this. Reload the page and try again."
- "Your other devices are signed out within a minute."
- "Pick someone from your organization or enter an email."
- "Page not found. There is no page at this address. The link may be old or mistyped."
- "Finish this run? 3 cases are not run yet and will stay Not run." and the same style for: delete a milestone, unlink a repository, delete a project, archive a case, new suite, edit a to-do.
