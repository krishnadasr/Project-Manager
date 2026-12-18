# Week 2 decisions

Judgement calls made while building. Each one has what, why and how to undo it. Items marked **later** are ideas parked for a future week.

| # | What | Why | How to undo |
|---|---|---|---|
| 1 | **later** (owner, 19 Dec): motion between nearby controls. (a) Tabs and segmented controls (project settings tabs, Board/List switch, filters): the selected highlight slides to the new tab and the content cross-fades. (b) Moving between neighbouring buttons (hover/focus in a toolbar or row actions): a shared highlight glides from one button to the next instead of jumping. Use the native View Transitions API / CSS transitions like the theme switch; no new dependency. Instant when `prefers-reduced-motion` is set. | Owner asked for it for a smoother feel; not in the Week 2 plan | Drop the item |
| 2 | `week-2` is branched from `fix/root-route` (PR #2, still open), not `main`, and starts with the owner's uncommitted 19 Dec tweaks (darker light borders, theme cross-fade; Week 1 DECISIONS #51) as their own commit | Without the root fix, opening `/` is blank; the tweaks were already approved | Rebase `week-2` onto `main` after PR #2 merges (no conflict expected) |
| 3 | PR #1 had no review comments, so Task 0 had nothing to fix | — | — |
| 4 | Board order is a `rank` (double) per ticket; a drop sends `statusId` + the midpoint between its neighbours. New tickets get their number as rank (bottom of the column). Reordering needs the same right as a status change and isn't written to the activity log. | One PATCH per drop, no renumbering of other cards | **later**: renumber a column when ranks get too close |
| 5 | The project page (`/projects/:id`) is the Board; List is `?view=list`. Nav **Board** opens the last project you opened (else the first). Supersedes Week 1 #46. | Canvas: Board/List switch on the project page | Add a project picker page |
| 6 | Filters and search run in the browser on the project's tickets (up to 500, as the list API already caps) | No new endpoint for the beta size | Move filters to the API when projects pass 500 tickets |
| 7 | Phones: columns swipe (CSS scroll-snap) with tabs on top; drag is off and cards move with the **Move to** menu (canvas MobileBoard note). Desktop keeps the menu too, for keyboard users. | Drag fights swipe on touch; keyboard access | — |
| 8 | Dev servers: `.claude/launch.json` gains `api-alt` (port 5181, builds to an artifacts folder) and `web-alt` (4300) | The owner's own `api`/`web` were running and held the build output | Delete the two entries |
