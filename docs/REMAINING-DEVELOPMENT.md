# Remaining development (all pending features, billing last)
Updated 24 Dec 2026 (Week 13) · Owner decision: build every remaining feature first, and do billing last.
Source: the requirements doc FR list, compared with the Week 1 to 7 reports and DECISIONS. "Missing" means not built. "Partial" means some of it ships. **Claude Code starts each week by checking this list against the code, because I matched it from reports, not from the source.**

## Gap list by requirement
| Area | Pending | Week |
|---|---|---|
| Tickets FR-4 | Epic type and hierarchy (4.1), milestone field (4.2), all link types: relates, duplicates, parent/child (4.3), checklists (4.4), field-history view (4.5), watchers, bulk edit, clone, move between projects (4.6) | 8 (done 20 Dec) |
| Milestones FR-3.4 | Milestones and releases with target dates | 8 (done 20 Dec) |
| My Day FR-9 | Reviews requested + mentions in the list, private to-dos (9.1, 9.5), pin/reorder (9.2), Today / This week / Later (9.3) | 8 (done 20 Dec) |
| Week 7 follow-ups | PWA `start_url=/app/`, mobile header menu, bundle split, legal draft banner in production | 8 (done 20 Dec) |
| QA FR-14 | Test cases, test runs, failed test → bug, In QA/Verified/Reopened states, release readiness | 9 (done 21 Dec) |
| Notifications FR-10 | Per-user preferences, daily digest, due soon / overdue / watched status / blocker escalated events | 9 (done 21 Dec) |
| Blockers FR-7.2 | Auto-escalation rule | 9 (done 21 Dec) |
| Standup FR-9.4 | End-of-day summary → async standup (canvas Standup screen) | 9 (done 21 Dec) |
| Git FR-15 | GitHub first (GitLab and Azure DevOps later): connect repo, key in branch/commit/PR, ticket shows Git info, automation rules, Git-based cycle time | 10 (GitHub done 21 Dec; GitLab, Azure DevOps later) |
| Search FR-11, 17.10 | Ctrl+K global search (tickets, projects, people, comments, file names), structured filters, permission-safe | 11 (done 22 Dec) |
| Views FR-5 | Swimlanes (5.1), table, calendar and timeline views (5.3), saved filters shareable by link (5.4) | 11 (done 22 Dec) |
| Drive leftovers FR-17 | Attach from Drive (17.5), PDF preview (17.7), file size limit 25 MB vs the doc's proposed 100 MB (decide), malware scan (paid; decide) | 11 (done 22 Dec; size limit and malware scan still to decide) |
| People FR-1, FR-2 | 2FA TOTP, with Admin able to make it mandatory (1.2); deactivate and reassign work (1.4); teams (2.2); org settings, working days and holidays (2.1); profile skills, capacity, time zone (2.4); org chart (2.3) | 12 (done 22 Dec) |
| Workload FR-6 | Workload view (6.2), assignment suggestion (6.3), over-capacity warning (6.4), sprint capacity check (5.2, 3.8) | 12 (done 22 Dec) |
| Admin FR-12 | Admin console complete (teams, templates, integrations), audit log (12.2), CSV/JSON export + CSV import (12.3) | 12 (done 22 Dec) |
| Insights FR-7, FR-8 | Cycle and lead time (7.1), activity feeds per project and user (7.5), Deep dive (8.1), customise widgets (8.5), cycle-time trend, upcoming milestones widget, workload heatmap | 13 (done 24 Dec; the 4-week capacity widget is the heatmap; Team velocity widget from the canvas proposed for after launch) |
| Onboarding FR-13 | Google / Microsoft sign-in (13.1, 1.5), onboarding wizard (13.2), sample project with demo data (13.3), activation events (13.4) | 13 (done 24 Dec; Google / Microsoft built but **switched off** until the brand and domain exist) |
| Theming FR-18 | 5 presets, custom theme builder (Business), org default glass levels | 13 (done 24 Dec; the custom builder is open to all until billing ships) |
| Timesheets FR-7.3 | Weekly timesheet reports (Phase 2 in the doc: after launch unless the owner moves it) | later |

## Order after the features
1. **Milestone 3 full test pass** (like Milestone 2). It covers every deferred case from Weeks 7 to 13.
2. **Billing** (`BILLING-PLAN.md`, Paddle sandbox by default). Billing tests run every week after that.
3. **Launch test phase**: E2E on 3 browsers, the full SEO, a11y and Lighthouse pass, devices, security, legal review.
4. **Paid launch**: brand and domain live, indexing on, live payments on.

## Owner decisions still open (needed before the week that uses them)
- File size limit: 25 MB (built) or 100 MB (proposed in FR-17.9). Malware scanning: paid, or skip it until revenue. **Week 11**
- ~~Google / Microsoft sign-in in this phase, or after launch.~~ Decided 24 Dec: built, switched off until brand and domain exist.
- Proposed for after launch, needs your OK: GitLab and Azure DevOps, weekly timesheet reports, AI insights, working-time cycle metrics, SCIM and enterprise SSO, Team velocity widget.
- Brand name + domain, billing country, payment provider. **Before billing**
