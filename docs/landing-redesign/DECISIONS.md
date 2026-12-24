# Public site redesign: liquid glass (24 Dec 2026)

reviewed: false

Owner request, outside the week plan (Milestone 3 was next). Branch `landing-redesign`, from `main` after PR 24.
Design boards: https://claude.ai/artifact/Hwx8aKzWDSDQjShyNLs9ux

## What was wrong (audit)
15 pages, 8 sizes (320, 390, 768, 1024, 1280, 1440, 1920 px wide and 844 x 390 landscape), light and dark.

| Page | Widths | Problem | Cause and fix |
|---|---|---|---|
| All | All | Sections and cards touch each other, headings stick to the block above | The gap was set on `<main>`, but the router wraps the page in its own element, so it never applied. It now sits on the page element. |
| All | All | Flat and old: the coloured backdrop was never visible, so the glass had nothing to show | The body colour painted over it. `app-site` is now its own layer. |
| All | All | Footer links 18 px high | Under the 24 px minimum (WCAG 2.2). Now 34 px. |
| All but home | All | "Skip to content" went to the home page | `#main` resolves against `<base href="/">`. It now moves focus to the page's own content. |
| Home | 390 and less | The product screenshot is too small to read | Phones show a crop of the working area. |
| Home | 1440, 1920 | Small text, empty right half, weak ending | New hero, larger type, navy call to action. |
| Features | 844 and up | 5 cards in 3 columns leave a hole | 2 + 3 grid; 1 + 2 + 2 on tablets. |
| Feature pages | 1024 and up | One small card next to a large picture, then stacked cards that touch | Full-width screen, then equal cards. |
| Pricing | 320 | "Compare plans" is cut off at the right | Table fits at 320 px. |
| Pricing | All | "$7per user" without a space; buttons at different heights | Fixed. |
| Privacy, Subprocessors | 320 | The services table runs off the screen (374 px in 320) | Each service is a small card. |

## Decisions
| # | What | Why | How to undo |
|---|---|---|---|
| 1 | The public pages no longer follow the canvas "Design · Marketing" boards; the boards linked above replace them. | Owner asked for a modern liquid-glass look. | Revert this branch. |
| 2 | Glass on every public card, header and footer. The canvas allows clear glass only on the Project health card. The app under `/app` is unchanged. | Same request. | `.lg` in `_marketing.scss`. |
| 3 | The glass strength still comes from `core/glass` (`--gc`). Reduced transparency makes every panel solid. | One place for glass (FR-18.2). | n/a |
| 4 | The hero has a **working health score**: four sliders, the app's real rule. | It shows what makes the product different in a few seconds. | Remove `health-demo.ts`. |
| 5 | That rule is a copy of `HealthConfig` (`HealthRules.cs`), because the public page has no API for it. | **If you change a health number, change `health-demo.ts` too**; its spec holds the numbers. | n/a |
| 6 | Headings use Manrope and text uses Inter, from `public/fonts`, under their own names. | No new package. The app keeps its own font. | `@font-face` in `_marketing.scss`. |
| 7 | Phones blur only the header; the other panels are plain translucent. No blur filter on the backdrop. | Speed on phones. | `max-width: 767px` block. |
| 8 | Grey text is darker on the public site (`--mk-mut`). | 4.5:1 on the coloured backdrop. | `_tokens.scss`. |
| 9 | New copy on the home page: section titles and eight smaller features. Each one is in the app today. **GitHub is left out** until the GitHub App is set up on the server. | Advertise only what works. | `MORE` in `home.ts`. |
| 10 | Legal pages: new layout and links between the six documents. **The wording is the same**, compared word for word. | Text awaits legal review. | `legal-page.ts`. |
| 11 | The scores in the feature-card drawings (85, 68, 44) are examples; the drawings are decoration, hidden from screen readers. | Not customer numbers. | `feature-grid.ts`. |
| 12 | The glass is toned down after the owner saw it: denser panels, softer rim, less colour boost, fainter orbs. | Owner: "liquid glass can reduce little bit". | `--mk-lg-drop`, `--mk-edge-hi` in `_tokens.scss`; `.lg`, `.mk-orb` in `_marketing.scss`. |
| 13 | Every feature page and the five tabs on the home page show a **short silent clip of the real app** instead of a screenshot. It loads only when on screen, has a Pause button, and waits for Play with reduced motion or data saver. Desktop and phone have their own recordings, in light and dark. | Owner asked for motion on the feature pages, then in the home tabs. | Revert the clip commits: that also brings back `public/shots` and the screenshot component. `scripts/shots.mts` now makes only the OG cards. |
| 14 | Clips are recorded by `scripts/clips.mts` with demo data and committed (`public/clips`, 24 files, up to 0.4 MB each; a visitor loads only the one on screen). WebM only; a browser that cannot play it keeps the still image. | No new package: it uses the ffmpeg that comes with Playwright. | Re-run the script after a UI change. |

## Checked
- 18 pages x 8 sizes x 2 themes: no sideways scroll, no cut-off text, no uneven cards, no small targets.
- Contrast measured on the real pixels behind 3,526 pieces of text: none under WCAG AA.
- axe (A, AA and best practice): no violations. Every keyboard stop has a visible focus ring.
- Initial JS 118.6 KB gzip (limit 250). Phone, slow 4G, 4x slower CPU, 5 runs: LCP 1.2 to 1.6 s, first cold run 3.0 s (2.3 s before the redesign); CLS 0.002.
- Chromium only. Safari, Firefox and real phones are in `docs/TEST-PLAN.md`.

## Seen, not changed
- The main button loses its colour for one frame while the page wakes up (hydration). It did that before the redesign too.
