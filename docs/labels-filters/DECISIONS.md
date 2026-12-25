# Project labels and shared filters: decisions (25 Dec 2026)

reviewed: false

The owner asked for these two features directly on 25 Dec 2026. They are approved scope, although no week plan lists them.

| # | What | Why | How to undo |
|---|---|---|---|
| 1 | Tickets keep their labels as text. The new table `tickets.labels` holds only labels added in Settings. A project's list = that table + every label in use. | Existing labels, imports and moved tickets work without a conversion, so nothing can be lost. | Drop the table; `LabelEndpoints.cs`. |
| 2 | Anyone who can edit a ticket can still type a new label. Only people with `project.settings.edit` rename or delete. **Open choice for the owner:** allow only labels from Settings. | That is how labels worked before. | Check the name against `tickets.labels` when a ticket is saved, and set `creatable` to false in `LabelPicker`. |
| 3 | Rename changes the label on all tickets and in saved filters. An existing name merges the two, after a second question. | A label is its name. | n/a (a merge cannot be split) |
| 4 | Deleting a label in use asks: take it off, or replace it. Each ticket's history keeps the old label. No notifications are sent. | No silent data loss, and no flood of emails. | `LabelEndpoints.cs`. |
| 5 | Shared filters extend saved views (FR-5.4). One table, one access rule. The migration only adds a table and columns with defaults. | Old saved views and their links keep working. | Migration `LabelsAndSharedFilters` down. |
| 6 | Who opens a filter: its owner, everyone in its projects, or picked people. They must also be able to open at least one of its projects. Everyone else gets the same 404 as for a filter that does not exist. | The answer must not reveal that a filter exists. | `ViewEndpoints.cs`. |
| 7 | A viewer sees only tickets of the projects they can open. The names of the other projects are not shown, and no hint is given that there are more. | Tenant and project rules win over the share list. | Same file. |
| 8 | Sharing needs `ticket.create` in every project of the filter. Without it you can still save it for yourself. | Same right as for shared views before. | Same file. |
| 9 | Only the owner edits a filter. The owner or a manager of its first project deletes it. | Others can save their own copy. | Same file. |
| 10 | Saving a board filtered on "me" stores your name, not "me". On the filter page "whoever opens it" is a separate choice. | Everyone who opens the link must see the same tickets. | `saved-views.ts`, `save()`. |
| 11 | A filter over several projects offers to do / in progress / done instead of status names. | Every project has its own statuses. | `filter-sentence.ts`. |
| 12 | Replacing a label in one project keeps the old label too in filters that cover several projects. | The other projects may still use it. | `LabelEndpoints.cs`. |
| 13 | The filter reads as a sentence whose words are the controls. The design canvas has no board for it. | The owner asked for something a bit creative. | `filter-sentence.ts`. |
| 14 | The board's Views menu asks before it deletes. | Deleting now also breaks a link other people use. | `saved-views.ts`, `remove()`. |

Limits: at most 500 tickets on the page (the count goes up to 5000), 20 projects per filter.

Later: label colours, export of a filter, sorting, relative dates ("next 7 days"), subscribing by email.

## New texts for you to approve
- Settings: "People pick from these on every ticket. A new label typed on a ticket joins the list for as long as a ticket uses it."
- "This filter isn’t available. It may have been deleted, or it isn’t shared with you. Ask the person who sent the link to add you, and check that you can open its project."
- "Who can open the link": "Only me", "Everyone in the project(s)", "Specific people".
- "Everyone sees only tickets from projects they can open themselves."
