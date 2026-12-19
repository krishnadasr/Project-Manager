// Page registry: routes, titles, descriptions, canonical URLs, sitemap.xml and the build-time page check all read this.
// Plain data: scripts/seo.ts imports it with Node's type stripping, so only erasable TypeScript here.
import { BRAND } from '../../core/brand';
import { FEATURES } from './features';

export interface PageInfo {
  /** Path without leading slash; '' is home. */
  path: string;
  title: string;
  description: string;
  /** False for pages that must not be listed or indexed (404). */
  sitemap: boolean;
  /** Has a visible FAQ (adds FAQPage JSON-LD). */
  faq?: boolean;
}

/** Public site origin, from BRAND. */
export const SITE_URL = `https://${BRAND.domain}`;

/** Placeholder brand or domain → every page says noindex, so the temporary host is never indexed. */
export const INDEXABLE = !BRAND.name.startsWith('[') && !BRAND.domain.endsWith('.invalid');

export const PAGES: readonly PageInfo[] = [
  { path: '', title: `${BRAND.name}: project management for software teams`, description: 'Tickets, sprints, QA and a Super Dashboard with a health score per project, in one app built for software teams. Free for up to 10 users.', sitemap: true },
  { path: 'features', title: `Features · ${BRAND.name}`, description: 'Dashboard and health score, sprints and backlog, QA workflow, project Drive and time tracking: what the app does for software teams.', sitemap: true },
  ...FEATURES.map((f) => ({ path: `features/${f.slug}`, title: `${f.name} · ${BRAND.name}`, description: f.summary, sitemap: true })),
  { path: 'pricing', title: `Pricing · ${BRAND.name}`, description: 'Free for up to 10 users. Pro $7 and Business $13 per user per month, billed yearly. Paid plans are free during the beta.', sitemap: true, faq: true },
  { path: 'about', title: `About · ${BRAND.name}`, description: `Who builds ${BRAND.name}, and why a project management tool only for software teams.`, sitemap: true },
  { path: 'contact', title: `Contact · ${BRAND.name}`, description: `Questions about ${BRAND.name}, the beta or pricing? Send a message; we reply within 2 working days.`, sitemap: true },
  { path: 'join-beta', title: `Join the beta · ${BRAND.name}`, description: 'Join the private beta waitlist: tell us your team size and role, confirm your email, and we will send an invite.', sitemap: true },
  { path: 'legal/privacy', title: `Privacy Policy · ${BRAND.name}`, description: `What personal data ${BRAND.name} collects, why, who processes it and how to export or delete it.`, sitemap: true },
  { path: 'legal/terms', title: `Terms of Service · ${BRAND.name}`, description: `The terms for using ${BRAND.name}: accounts, acceptable use, plans, liability and ending the service.`, sitemap: true },
  { path: 'legal/cookies', title: `Cookie Policy · ${BRAND.name}`, description: `Which cookies and local storage ${BRAND.name} uses, which need consent, and how to change your choice.`, sitemap: true },
  { path: 'legal/acceptable-use', title: `Acceptable Use Policy · ${BRAND.name}`, description: `What you may not do with ${BRAND.name}, and what happens if a workspace breaks the rules.`, sitemap: true },
  { path: 'legal/subprocessors', title: `Subprocessors · ${BRAND.name}`, description: `The companies that process data for ${BRAND.name}, what for, and in which region.`, sitemap: true },
  { path: 'legal/dpa', title: `Data Processing Agreement · ${BRAND.name}`, description: `Summary of the ${BRAND.name} Data Processing Agreement for Business customers; the full DPA is available on request.`, sitemap: true },
  { path: '404', title: `Page not found · ${BRAND.name}`, description: 'The page may have moved. Go to the home page or sign in.', sitemap: false },
];

/** Absolute canonical URL for a registry path. */
export const canonical = (path: string): string => `${SITE_URL}/${path}`;

/** Registry entry for a path (null when the path is not a marketing page). */
export const pageFor = (path: string): PageInfo | null => PAGES.find((p) => p.path === path) ?? null;
