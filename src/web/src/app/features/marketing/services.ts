// Services config: turning a service on adds it to the Privacy policy and the Subprocessors list automatically.
// Regions come from docs/DEPLOY-AZURE.md. Plain data (read by scripts/seo.ts too).

export interface ServiceInfo {
  id: string;
  enabled: boolean;
  name: string;
  provider: string;
  purpose: string;
  /** Where the data is processed or stored. */
  region: string;
  /** What personal data it receives. */
  data: string;
  /** Needs the visitor's consent (analytics); necessary services don't. */
  consent: boolean;
}

/** GA4 measurement id (G-XXXX). Empty = no analytics at all, whatever the visitor chooses. */
export const GA4_ID = '';
/** Search Console HTML-tag verification token. Empty = no tag. */
export const SEARCH_CONSOLE_TOKEN = '';

export const SERVICES: readonly ServiceInfo[] = [
  {
    id: 'hosting',
    enabled: true,
    name: 'Microsoft Azure',
    provider: 'Microsoft Corporation',
    purpose: 'Hosting the app, its database and file storage',
    region: 'East Asia (Hong Kong)',
    data: 'All account and workspace data, uploaded files',
    consent: false,
  },
  {
    id: 'email',
    enabled: true,
    name: 'Gmail SMTP',
    provider: 'Google LLC',
    purpose: 'Sending account, invite, waitlist and notification emails',
    region: 'Global (Google data centres)',
    data: 'Email address, name, email content',
    consent: false,
  },
  {
    id: 'analytics',
    enabled: GA4_ID !== '',
    name: 'Google Analytics 4',
    provider: 'Google LLC',
    purpose: 'Counting visits and sign-ups on the marketing site, only after you accept',
    region: 'United States',
    data: 'Pseudonymous device id, pages viewed, approximate location',
    consent: true,
  },
  {
    id: 'payments',
    enabled: false, // Week 8
    name: '[PLACEHOLDER] payment provider',
    provider: '[PLACEHOLDER]',
    purpose: 'Billing and invoices',
    region: '[PLACEHOLDER]',
    data: 'Name, billing address, payment details (held by the provider, not by us)',
    consent: false,
  },
];

/** The services in use now. */
export const activeServices = (): ServiceInfo[] => SERVICES.filter((s) => s.enabled);
