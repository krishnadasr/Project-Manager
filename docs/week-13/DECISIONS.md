# Week 13 decisions

reviewed: false

## Task 0: Week 12 follow-ups
| # | What | Why | How to undo |
|---|---|---|---|
| 1 | The two-factor QR code is proven in a test by a reader written from the standard (`shared/testing/qr-decode.ts`), not by a package. The manual key always shows next to it. | A reader package would be a new dependency. | Use a QR package after your OK. |
| 2 | Sign-ins with an unknown email go to a **platform security log** (App Insights, event 4102 for a burst): IP and a SHA-256 of the email, cut short. Not in any org's audit log. | The attempt belongs to no org. A hash without a secret can be guessed for a known address; it only keeps addresses out of the log. | `SecurityLog.cs`. |
| 3 | Burst = 10 from one address or 50 in total within 5 minutes. It emails `Admin:Emails`. Counted per API instance. | Simple, right for one instance. | Same file; use Redis when the API scales out. |
| 4 | Exports are written through a temporary file, not in memory. | Small change, no size limit from memory. | `ExportBuilder.cs`. |

## Task 1: Insights (FR-7.1, 7.5, 8.1, 8.3 to 8.5, 15.5)
| # | What | Why | How to undo |
|---|---|---|---|
| 5 | Cycle time = first time in any "in progress" status to the **first** Done or Verified. A reopened ticket keeps its first end. | "Done" must not move later and change old numbers. | `FlowRecorder.cs`. |
| 6 | Tickets that never started count for lead time only. Tickets created as already done count for neither. | They have no cycle. | Same. |
| 7 | Calendar time, weekends included. Percentiles use nearest rank. | Plan. | n/a |
| 8 | Days and weeks use the **project's time zone**, computed in .NET and not in PostgreSQL. | PostgreSQL rejects some browser zone names (`Asia/Calcutta`). | `Dates.DateIn`. |
| 9 | Data comes from two small tables: one row per ticket, one row per project and day. Existing tickets are filled in from their history. | Percentiles need every ticket, so weekly totals are not enough. | Migration `Week13Insights`. |
| 10 | The cumulative flow chart groups statuses into To do, In progress, Done. | Projects have different statuses. | `flow-chart.ts`. |
| 11 | Git stage times cover the tickets finished in the chosen period. | Same set as the cycle-time figures next to them. | `InsightQueries.cs`. |
| 12 | The drill-down is a list on the Deep dive page itself. | The board can't filter by "finished in week X". | n/a |
| 13 | A milestone is Late after its target date. It is "At risk" with blocked or overdue tickets, or when the share of time used is more than 20 points ahead of the share of tickets done. The reason is shown. | The plan gives no rule. | `InsightQueries.Risk`. |
| 14 | A saved dashboard keeps its widgets. A widget added in a later release appears only in the library. The top figures row stays fixed. Customize is hidden on phones; arrow keys move and resize on desktop. | A layout must not change by itself; dragging needs room. | `customize.ts`. |
| 15 | **Not built from the canvas:** the Team velocity widget and the Workload heatmap in the library. | Not in the plan; the capacity widget already shows 4 weeks. | Later, if you want them. |

## Task 2: Onboarding (FR-13.2 to 13.4)
| # | What | Why | How to undo |
|---|---|---|---|
| 16 | The sample project counts in org-wide numbers **until a real project exists**, then drops out. It never sends reminders or escalations. | A new person sees full screens; a real team sees only real numbers. | `WorkQueries.ScopeAsync`. |
| 17 | No demo users are created; names in the sample are plain text. It uses the normal Scrum statuses. | Users would take seats of the 10. | `SampleSeeder.cs`. |
| 18 | Deleting the sample needs the right to archive projects. The address refuses real projects (409). | It deletes for good. | `SampleEndpoints`, Projects. |
| 19 | Activation steps are our own events, with the org id hashed; Google Analytics is not used inside the app. The funnel is for operators (`Admin:Emails`); everyone else gets 404. | No tracking consent is asked inside the app. | `Activation.cs`. |
| 20 | Existing orgs count as "set up" and never see the wizard. | They have work already. | Migration `Week13Setup`. |
| 21 | Four wizard steps; the finish is My Day. When all is done the Getting started card says "Done, close" and does not vanish by itself. | A card that disappears looks like an error. | `welcome.ts`, `getting-started.ts`. |
| 22 | Deleting a project now also deletes its Git links and automations. | Found while testing: they stayed behind. | Tickets `DeleteProjectTickets`. |

## Task 3: Theming (FR-18)
| # | What | Why | How to undo |
|---|---|---|---|
| 23 | "5 presets" = the default and four more, as on the canvas. | Canvas wins. | `org-theme.ts`. |
| 24 | The custom builder is a Business feature, **open to everyone until billing ships** (`Plans.BillingLive = false`). | Nobody can buy Business yet. | Set it to `true` with billing. |
| 25 | Contrast is checked in the browser and again on the server. Text and links need 4.5:1, the accent 3:1. Status colours are checked against the background too. Quiet text, borders and cards are derived from the chosen colours. | Plan, and rule 4 (server decides). | `ThemeRules`, `org-theme.ts`. |
| 26 | A custom theme starts with the darker sand `#7A5C2E`. The brand sand `#C9A36B` stays decoration in the default look. | `#C9A36B` on `#FAF6EF` is 2.18:1 and fails. | n/a |
| 27 | **Not built from the canvas:** the switch "Let people change it for themselves". A personal choice always wins. "Reset" in Profile goes back to the org's levels. | The plan says so. | Later. |
| 28 | The org's look is kept in the browser, so it is there from the first paint. Public pages keep the brand look. After signing out, the sign-in page keeps the last org's look. | No flash of the wrong colours. | Key `pm.org`. |
| 29 | Inter, Manrope and Source Sans 3 are three files in the app (102 kB), loaded only when chosen, with their licences. You approved this. | No calls to Google Fonts. | `public/fonts`. |

## Task 4: Google and Microsoft sign-in, switched off (FR-13.1, 1.5)
| # | What | Why | How to undo |
|---|---|---|---|
| 30 | Packages `Microsoft.AspNetCore.Authentication.Google` and `.MicrosoftAccount` 10.0.16. You approved both. | Plan. | `Directory.Packages.props`. |
| 31 | On only when `Auth:External:Enabled` is true **and** the provider has a client id and secret. While off, no address of it exists (404) and no button shows. | Plan. | Config. |
| 32 | An address that already has an account goes to the password form. After that sign-in, and its two-factor code if on, the two are connected. Only the account with the **same** address can take the waiting login. | Never merge by email. | `ExternalAuthEndpoints.cs`. |
| 33 | Google confirms that an address is verified, so a new person is signed in at once. Microsoft does not say it, so a new Microsoft person gets our verification email first. | Anyone could put another person's address in a Microsoft account. | `Who()`. |
| 34 | A new person still fills in name, workspace, terms and the beta code. Two-factor asks for our own code, also after Google. | Same rules as the password sign-up. | n/a |
| 35 | Connected sign-ins can be removed in Profile → Security. The last way to sign in can't be removed. Both are in the audit log. | Added: without it a connection can never be undone. | Same file. |
| 36 | Someone without a password must set one ("Forgot password?") before turning two-factor off. Accepting a teammate's invite still asks for a password. | Existing forms ask for it; the feature is off. | Before switching on: decide if invites need the buttons. |
