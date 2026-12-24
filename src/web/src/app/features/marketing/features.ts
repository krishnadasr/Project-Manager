// Feature registry: every feature page, the home grid and the sitemap read this one list.
// Plain data, no Angular imports: scripts/seo.ts reads it at build time too.
// Copy drafted by Claude: reviewed: false (owner approves before launch).

export interface FeatureSection {
  title: string;
  body: string;
}

export interface Feature {
  slug: string;
  /** Short name for nav and cards. */
  name: string;
  /** One line for the home grid and the meta description start. */
  summary: string;
  h1: string;
  intro: string;
  sections: FeatureSection[];
  /** What happens in its clip (files public/clips/<slug>-*, made by scripts/clips.mts). */
  clip: string;
  reviewed: false;
}

export const FEATURES: readonly Feature[] = [
  {
    slug: 'dashboard',
    name: 'Dashboard & health score',
    summary: 'See which project needs you first: a pulse strip, a health score from 0 to 100 and blockers sorted by age.',
    h1: 'Super Dashboard: every project’s health at a glance',
    intro:
      'Status meetings exist because nobody can see where things stand. The Super Dashboard gives each project a health score worked out from the sprint, blockers, reopened tickets and scope changes, and shows what moved it.',
    sections: [
      { title: 'Pulse', body: 'A strip at the top of the app with what changed since you last looked: new blockers, tickets waiting on you and sprint progress.' },
      { title: 'Health score', body: 'Starts at 100 and loses points for schedule slip, tickets blocked for more than three days, a high reopen rate and scope added mid-sprint. Healthy, at risk or off track, with the reasons listed and a history chart.' },
      { title: 'Blockers by age', body: 'Blocked tickets are flagged with a reason and listed oldest first, so the one that has waited a week is not buried under today’s.' },
    ],
    clip: 'Open a project and see its health score with the reasons listed. Each reason links to the work behind it.',
    reviewed: false,
  },
  {
    slug: 'sprints',
    name: 'Sprints & backlog',
    summary: 'Plan sprints from the backlog, estimate in points or hours, and watch the burndown day by day.',
    h1: 'Sprints and backlog that stay out of your way',
    intro: 'Drag tickets from the backlog into a sprint, start it, and follow the burndown. When the sprint ends, unfinished work moves where you choose.',
    sections: [
      { title: 'Backlog', body: 'One ordered list per project. Team leads and project managers plan; everyone else sees the plan.' },
      { title: 'Estimates your way', body: 'Story points or hours, set per project. Sprint progress and the health score use the same unit.' },
      { title: 'Burndown', body: 'A day-by-day chart of remaining work against the ideal line, readable by screen readers too.' },
    ],
    clip: 'Plan the next sprint: move tickets in, watch the capacity bar, then start it and get the burndown.',
    reviewed: false,
  },
  {
    slug: 'qa',
    name: 'QA workflow',
    summary: 'Ready for QA is a real status: testers pass or fail tickets, bugs carry severity, and reopens count against health.',
    h1: 'QA built into the workflow, not bolted on',
    intro: 'Software teams test. The board has a Ready for QA column, a Tester role that can pass or fail work, and bug tickets with severity, so quality shows up in the same place as progress.',
    sections: [
      { title: 'Tester role', body: 'Testers work tickets like developers and can also pass or fail them in QA. Permissions are checked on the server.' },
      { title: 'Bugs with severity', body: 'Bug tickets carry severity and priority separately, so a cosmetic bug and a data-loss bug do not look the same.' },
      { title: 'Reopen rate', body: 'Tickets that come back from Done are counted over the last 14 days and feed the project health score.' },
    ],
    clip: 'A test run: pass one case, fail the next with a note, and turn it into a bug with the steps, expected and actual result filled in.',
    reviewed: false,
  },
  {
    slug: 'drive',
    name: 'Files & Drive',
    summary: 'A Drive per project: folders, previews and ticket attachments next to the work they belong to.',
    h1: 'Project Drive: files next to the work',
    intro: 'Specs, screenshots and logs end up scattered across chat and email. Each project gets its own Drive, and files attached to tickets live there too.',
    sections: [
      { title: 'Folders and previews', body: 'Folders per project, image thumbnails, and a “used in” list that shows which tickets a file is attached to.' },
      { title: 'Attachments', body: 'Paste or drop files on a ticket; they land in the project Drive. Files up to 25 MB each.' },
      { title: 'Clear storage limits', body: 'Storage is shown per workspace, with the plan limit next to it.' },
    ],
    clip: 'Open a folder, pick a file, and see which tickets use it.',
    reviewed: false,
  },
  {
    slug: 'time',
    name: 'Time tracking',
    summary: 'Log time on tickets and see the week on one timesheet.',
    h1: 'Time tracking without a separate tool',
    intro: 'Log time where the work happens: on the ticket. A weekly timesheet adds it up per day and per ticket.',
    sections: [
      { title: 'Log on the ticket', body: 'Add time with a note from the ticket panel. Project managers can correct entries; everyone else edits their own.' },
      { title: 'Weekly timesheet', body: 'One week per screen, totals per day, and a link back to each ticket.' },
    ],
    clip: 'Log an hour and a half on a ticket, and it is on the week’s timesheet.',
    reviewed: false,
  },
];
