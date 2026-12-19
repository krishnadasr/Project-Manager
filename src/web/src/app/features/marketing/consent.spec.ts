import { TestBed } from '@angular/core/testing';
import { CONSENT_KEY, CONSENT_MAX_AGE_MS, Consent, GA4_MEASUREMENT_ID } from './consent';

const gaScripts = () => document.head.querySelectorAll('script[src*="googletagmanager.com"]').length;

describe('consent', () => {
  beforeEach(() => {
    localStorage.clear();
    document.head.querySelectorAll('script[src*="googletagmanager.com"]').forEach((s) => s.remove());
    TestBed.configureTestingModule({ providers: [{ provide: GA4_MEASUREMENT_ID, useValue: 'G-TEST' }] });
  });

  it('loads no GA before "Accept", and GA after it', () => {
    const consent = TestBed.inject(Consent);
    consent.start();
    expect(consent.open()).toBe(true);
    expect(gaScripts()).toBe(0);

    consent.set('accepted');

    expect(gaScripts()).toBe(1);
    expect(JSON.parse(localStorage.getItem(CONSENT_KEY)!).choice).toBe('accepted');
  });

  it('"Necessary only" never loads GA, and a choice older than 6 months asks again', () => {
    TestBed.inject(Consent).set('rejected');
    expect(gaScripts()).toBe(0);

    localStorage.setItem(CONSENT_KEY, JSON.stringify({ choice: 'accepted', at: Date.now() - CONSENT_MAX_AGE_MS - 1000 }));
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({ providers: [{ provide: GA4_MEASUREMENT_ID, useValue: 'G-TEST' }] });
    const again = TestBed.inject(Consent);
    again.start();
    expect([again.choice(), again.open(), gaScripts()]).toEqual([null, true, 0]);
  });
});
