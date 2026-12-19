// Every legal detail in one place. All [PLACEHOLDER] until the owner decides the billing country and registration.
// Legal text is a template: a qualified person reviews it before paid launch. reviewed: false.

export const PLACEHOLDER = '[PLACEHOLDER]';

export const LEGAL = {
  companyName: PLACEHOLDER,
  companyAddress: PLACEHOLDER,
  companyRegistration: PLACEHOLDER,
  contactEmail: PLACEHOLDER,
  privacyEmail: PLACEHOLDER,
  governingLaw: PLACEHOLDER,
  country: PLACEHOLDER,
  /** False until the legal check: legal pages show the draft banner. */
  reviewed: false,
} as const;

export interface LegalVersion {
  version: string;
  date: string;
  change: string;
}

/**
 * Change log per document, newest first. A change to Terms or Privacy adds a line here.
 * Terms' current version is also stored per user at sign-up: keep it equal to Legal.TermsVersion in src/platform/Legal.cs.
 */
export const LEGAL_HISTORY: Record<string, LegalVersion[]> = {
  terms: [{ version: '0.1', date: '2026-12-19', change: 'First draft for the private beta.' }],
  privacy: [{ version: '0.1', date: '2026-12-19', change: 'First draft for the private beta.' }],
  cookies: [{ version: '0.1', date: '2026-12-19', change: 'First draft.' }],
  'acceptable-use': [{ version: '0.1', date: '2026-12-19', change: 'First draft.' }],
  subprocessors: [{ version: '0.1', date: '2026-12-19', change: 'First list, generated from the services config.' }],
  dpa: [{ version: '0.1', date: '2026-12-19', change: 'Summary page; full DPA available on request.' }],
};

/** LEGAL keys still [PLACEHOLDER]; the build lists them and the draft banner stays while any remain. */
export const LEGAL_PLACEHOLDERS = Object.entries(LEGAL)
  .filter(([, v]) => v === PLACEHOLDER)
  .map(([k]) => k);

/** Version a new user accepts at sign-up. */
export const TERMS_VERSION = LEGAL_HISTORY['terms'][0].version;
