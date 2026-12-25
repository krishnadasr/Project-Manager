# Full app check: display and functions (25 Dec 2026)

reviewed: false · Branch `ui-audit` · Not pushed, not deployed

## What was checked
| Check | How | Result |
|---|---|---|
| Every screen | 80 screens at 320, 390, 768, 1024, 1280, 1440 and 1920 px, light and dark shared between them | No sideways page scroll, no cut-off controls, no missing spaces |
| Every control | A script clicked every button, link, tab, menu and list on every signed-in screen, at 1280 and 390 px | 1 server error found and fixed |
| Whole flows | 110 flows with real input, in fresh organizations: tickets 20, board, sprints and QA 23, admin and Drive 26, accounts 23, roles 10, new layout 8 | 110 pass, run again after the layout changes |
| Roles | Every main page opened as Org Admin, Team Lead, Developer, Tester, Viewer and Guest | 1 error found and fixed |
| Accessibility (WCAG 2.2 AA, axe) | Every screen, light and dark, 1280, 768 and 390 px, also with the Filters panel and the tablet menu open | 0 problems left |
| `Smoke.Security` | | 52/52 |
| .NET tests | Accounts 24, Notifications 9, Orgs 15, Projects 33, Tickets 91 | all pass |
| Web unit tests, lint, build | | 94/94, pass, 119.2 kB gzip (limit 250) |
| End-to-end tests (Chromium) | `beta-flow`, `m2-flows`, `a11y` | 9/9 |

## The problem you reported
The board filter bar: icons no longer stick to their labels, view tabs are centred, "Due from … to …" stays on one line, and the filter boxes have even widths and arrows.

## Functions that were broken
| # | What went wrong | Now |
|---|---|---|
| 1 | Opening the two-factor setup page signed out your other devices, even if you never finished it | Nothing changes until you confirm a code |
| 2 | A guest's own Profile page said "You don't have permission" | Guests can read and edit their own profile, and still nobody else's |
| 3 | A new ticket added on a sprint board went to the backlog, so it seemed to vanish | It joins the sprint you are looking at. Without the right to plan sprints, the message says it is in the backlog |
| 4 | After "New ticket" in the top bar, the board, backlog, My Day and dashboard kept showing the old list | They refresh by themselves |
| 5 | "New ticket" in the top bar ignored the project you had open | It starts with that project |
| 6 | Pulse pills (Blocked, Overdue, Due today) all opened the plain dashboard | Each opens its own list of tickets |
| 7 | A private to-do could not be edited or deleted, and clicking it did nothing | Click it to edit. Edit and Delete are in its menu |
| 8 | "Create project" previewed statuses that differed from what was created | The preview comes from the server, with your org's own templates |
| 9 | The first save of notification settings could fail with a server error | Fixed |
| 10 | Ticking a checklist item that someone just deleted gave a server error | A clear message: "Someone else just changed or deleted this" |
| 11 | An Org Admin could pick a new role for an Owner, and then got an error | The choice is locked. Only an Owner can change an Owner (the server always refused it) |
| 12 | Cancelling "New suite" in QA left the suite box on "New suite" | It goes back to the old suite |
| 13 | An unknown page said "Coming never" | A real "Page not found" page. An unknown settings tab opens General |
| 14 | On a project page the side menu marked "Projects" | It marks Board, Backlog, Releases, QA or Drive |
| 15 | After a restore from the Drive trash, the file's panel stayed open | It closes, like after a delete |
| 16 | Project settings showed an empty time zone in Chrome, because Chrome lists Asia/Kolkata under its old name | The saved zone is always shown. The setup page got the same fix |

## Display fixes
- **Tables**: long tables scroll inside their box, they are no longer cut off (Projects, Admin, Settings, Workload). Title and name columns keep a readable width.
- **Missing spaces** such as "Card formBlocked" on the board, backlog, milestones, people, QA and fields.
- **Charts**: burn-down and burn-up no longer grow until their text is bigger than the page text.
- **Calendar and timeline**: milestone names are cut neatly, the diamond sits on its line, dates look the same for everyone (25 Dec 2026), "1 ticket has", not "1 tickets have".
- **Drop-down lists**: their text starts at the same place as in the other boxes (it was 4 px to the right).
- **Phones**: larger checkboxes and links, and the selected settings tab scrolls into view.
- **Browser pop-ups** (delete, rename, finish a run) are now the app's own dialogs, in light and dark.
- **Screen readers**: search, capacity cells, weekday buttons, lead-time columns and scroll areas have correct names.

## Layout changes (approved by you on 25 Dec, done)
1. **Board filters.** Search, Sprint and Assignee stay visible. The rest is behind a "Filters" button that shows how many are on, with "Clear these filters" inside. One row on a laptop instead of three. On a phone the board now starts on the first screen.
2. **Side menu on tablets** (768 to 1023 px). Icons only, 68 px instead of 236. The names slide out over the page on hover or with the keyboard. A touch screen has no hover: there the menu stays icons only, and a tap opens the page.
3. **One "New ticket" button** on the board, in the top bar. It adds to the sprint you are looking at. "+ Add" in each column stays.
4. **Archive** is at the bottom of General in the project settings. Old links to the Archive tab open General. People who cannot archive do not see it, unless the project is archived.

## Seen, not changed
- The board does not move by itself when a colleague moves a ticket. Only notifications and the dashboard are live. This was never planned, so it needs your decision.
- Making someone an Owner, and removing a project member, happen at once without a question.
- The Kanban template has the same statuses as Scrum.
- "Sign out other devices" takes up to one minute (server setting). The text now says so.

## Not checked
The design canvas: screens were checked for alignment and use, not compared with it board by board. Also not checked: Safari, Firefox and real phones, a real screen reader, slow networks, and real Google, Microsoft and GitHub accounts. These are in `docs/TEST-PLAN.md`.
