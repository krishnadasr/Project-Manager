// Legal page templates. Every company detail comes from legal.config.ts ([PLACEHOLDER] until the owner decides);
// Privacy and Subprocessors list the enabled services from services.ts. Draft: not legal advice, reviewed: false.
import { BRAND } from '../../core/brand';
import { LEGAL } from './legal.config';
import { ServiceInfo, activeServices } from './services';

export interface LegalSection {
  id: string;
  h: string;
  paras: string[];
  /** Bullet list after the paragraphs. */
  list?: string[];
  /** Services table (subprocessors). */
  services?: ServiceInfo[];
}

export interface LegalDoc {
  title: string;
  sections: LegalSection[];
}

const who = `${LEGAL.companyName} (“we”), ${LEGAL.companyAddress}, registration ${LEGAL.companyRegistration}`;
const contact = `Write to ${LEGAL.contactEmail}.`;

/** The legal pages, in footer order. */
export const LEGAL_LINKS = [
  { id: 'terms', name: 'Terms' },
  { id: 'privacy', name: 'Privacy' },
  { id: 'cookies', name: 'Cookies' },
  { id: 'acceptable-use', name: 'Acceptable use' },
  { id: 'subprocessors', name: 'Subprocessors' },
  { id: 'dpa', name: 'DPA' },
] as const;

/** Builds one legal document. */
export function legalDoc(id: string): LegalDoc {
  const services = activeServices();
  switch (id) {
    case 'privacy':
      return {
        title: 'Privacy Policy',
        sections: [
          { id: 'who', h: '1. Who we are', paras: [`${BRAND.name} is run by ${who}. We are the controller for data about visitors and account holders, and the processor for data your workspace stores in the app. Privacy questions: ${LEGAL.privacyEmail}.`] },
          {
            id: 'data',
            h: '2. What we collect',
            paras: ['We collect only what the service needs:'],
            list: [
              'Account: name, email address, password hash, the Terms version you accepted and when.',
              'Workspace content: projects, tickets, comments, files and time entries you or your team add.',
              'Waitlist and contact forms: email, team size, role, and your message.',
              'Technical: IP address and request logs, kept for security and rate limiting.',
              ...(services.some((s) => s.id === 'analytics') ? ['Analytics, only if you accept: pages viewed and a pseudonymous device id.'] : []),
            ],
          },
          { id: 'why', h: '3. Why and on what basis', paras: ['To provide the service you signed up for (contract); to keep it secure and prevent abuse (legitimate interest); to send the beta emails you asked for (consent, which you can withdraw); and analytics only with your consent.'] },
          { id: 'processors', h: '4. Who processes it', paras: ['These services process data for us. The list updates whenever we add or remove one:'], services },
          { id: 'keep', h: '5. How long we keep it', paras: ['Account and workspace data: while the account exists. Deleted accounts are anonymized at once. Waitlist entries: until the beta ends or you ask us to remove them. Contact messages and server logs: [PLACEHOLDER: retention periods, set by the owner].'] },
          { id: 'rights', h: '6. Your rights', paras: [`You can download your data as a JSON file and delete your account from your Profile at any time. You can also ask us to access, correct, restrict or erase your data, or object to processing. ${contact} You may complain to your data protection authority.`] },
          { id: 'transfers', h: '7. International transfers', paras: ['Some services process data outside your country (see the regions above). Where the law requires it, transfers rely on standard contractual clauses or an adequacy decision.'] },
          { id: 'changes', h: '8. Changes', paras: ['We log every change in the version history below and tell account holders by email about important ones.'] },
        ],
      };
    case 'terms':
      return {
        title: 'Terms of Service',
        sections: [
          { id: 'agree', h: '1. Agreement', paras: [`These Terms are between you and ${who}. By creating an account you agree to them; the version you accepted is recorded with your account.`] },
          { id: 'account', h: '2. Accounts and workspaces', paras: ['You must give a valid email address and keep your password safe. The person who creates a workspace is its Owner and is responsible for who they invite. An Owner must hand over ownership before deleting their account.'] },
          { id: 'use', h: '3. Acceptable use', paras: ['You must follow the Acceptable Use Policy. We may suspend a workspace that breaks it.'] },
          { id: 'content', h: '4. Your content', paras: ['You own what you put in the service. You give us the rights we need to host and show it to the people you share it with, and nothing more.'] },
          { id: 'beta', h: '5. Beta and plans', paras: ['The service is in beta and may change. Paid plans are free during the beta. Before billing starts we will tell workspace Owners the price and the date; you choose whether to continue.'] },
          { id: 'liability', h: '6. Warranty and liability', paras: ['The service is provided “as is” during the beta. To the extent the law allows, our total liability is limited to the amount you paid us in the 12 months before the claim. [PLACEHOLDER: final wording after legal review.]'] },
          { id: 'end', h: '7. Ending', paras: ['You can delete your account at any time from your Profile. We may end the service with 30 days’ notice, and you can export your data during that time.'] },
          { id: 'law', h: '8. Governing law', paras: [`These Terms are governed by the law of ${LEGAL.governingLaw}, and disputes go to the courts of ${LEGAL.country}.`] },
        ],
      };
    case 'cookies':
      return {
        title: 'Cookie Policy',
        sections: [
          { id: 'necessary', h: '1. Necessary storage (always on)', paras: ['These make the service work and need no consent:'], list: ['pm.auth: sign-in cookie, 14 days, only after you sign in.', 'pm.theme and glass settings: your light/dark and glass choices, in local storage.', 'pm.consent: your cookie choice, kept for 6 months.'] },
          {
            id: 'analytics',
            h: '2. Analytics (only if you accept)',
            paras: [
              services.some((s) => s.id === 'analytics')
                ? 'Google Analytics 4 sets _ga cookies on the marketing pages only, after you click Accept. It never runs inside the app.'
                : 'No analytics are switched on at the moment. If we add them, they will run only after you click Accept.',
            ],
          },
          { id: 'choice', h: '3. Changing your choice', paras: ['Use “Cookie settings” in the footer of any page. We ask again after 6 months.'] },
        ],
      };
    case 'acceptable-use':
      return {
        title: 'Acceptable Use Policy',
        sections: [
          { id: 'not', h: '1. You may not', paras: ['Use the service to:'], list: ['break the law or anyone’s rights, including intellectual property and privacy;', 'upload malware or try to break, probe or overload the service;', 'access other workspaces or accounts without permission;', 'send spam through invites or notifications;', 'resell the service without our written agreement.'] },
          { id: 'enforce', h: '2. What we do', paras: [`We may remove content or suspend a workspace that breaks these rules, and we tell the Owner why unless the law forbids it. Report abuse: ${LEGAL.contactEmail}.`] },
        ],
      };
    case 'subprocessors':
      return {
        title: 'Subprocessors',
        sections: [
          { id: 'list', h: 'Current subprocessors', paras: ['Generated from our services configuration: when we add a service, it appears here and in the Privacy Policy.'], services },
          { id: 'notice', h: 'Changes', paras: ['Business customers with a DPA are told about new subprocessors before they start.'] },
        ],
      };
    default:
      return {
        title: 'Data Processing Agreement',
        sections: [
          { id: 'summary', h: '1. Summary', paras: ['When your workspace stores personal data in the app, you are the controller and we are the processor. The DPA sets out how we handle it, following GDPR Article 28.'] },
          { id: 'covers', h: '2. What it covers', paras: [], list: ['We process data only on your instructions, to provide the service.', 'People with access are bound by confidentiality.', 'Security measures: encryption in transit, tenant isolation tested every week, access on a need-to-know basis.', 'Subprocessors as listed on the Subprocessors page, with notice before changes.', 'Help with data subject requests, and breach notice without undue delay.', 'Deletion or return of data when the contract ends.'] },
          { id: 'request', h: '3. Getting the DPA', paras: [`The full DPA is available on request for Business customers. ${contact}`] },
        ],
      };
  }
}
