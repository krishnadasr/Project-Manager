import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Type } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { SignIn } from './sign-in';
import { SignUp } from './sign-up';

/** Renders a page with the given providers switched on. */
async function page(type: Type<unknown>, providers: string[], inputs: Record<string, string> = {}): Promise<HTMLElement> {
  TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])] });
  const f = TestBed.createComponent(type);
  for (const [k, v] of Object.entries(inputs)) f.componentRef.setInput(k, v);
  f.detectChanges();
  const http = TestBed.inject(HttpTestingController);
  http.match('/api/public/sign-in-options').forEach((r) => r.flush({ providers }));
  http.match('/api/auth/external/pending').forEach((r) => r.flush({ provider: 'Google', email: 'gina@x.dev', name: 'Gina' }));
  await new Promise((r) => setTimeout(r)); // the answers arrive as promises
  await f.whenStable();
  f.detectChanges();
  return f.nativeElement as HTMLElement;
}

describe('Google and Microsoft sign-in (required test 7)', () => {
  for (const type of [SignIn, SignUp]) {
    it(`${type.name.replace('_', '')} shows no buttons while the flag is off`, async () => {
      const el = await page(type, []);
      expect(el.textContent).not.toMatch(/Google|Microsoft/);
      expect(el.querySelector('a[href^="/api/auth/external"]')).toBeNull();
    });

    it(`${type.name.replace('_', '')} shows the providers that are on`, async () => {
      const el = await page(type, ['Google', 'Microsoft']);
      expect([...el.querySelectorAll('a[href^="/api/auth/external"]')].map((a) => a.textContent?.trim())).toEqual(['Continue with Google', 'Continue with Microsoft']);
    });
  }

  it('asks for the password once when the address already has an account', async () => {
    const el = await page(SignIn, ['Google'], { external: 'link' });
    expect(el.querySelector('[role=status]')?.textContent).toContain('password once');
    expect(el.querySelector('a[href^="/api/auth/external"]')).toBeNull();
  });

  it('finishes a sign-up without email and password fields', async () => {
    const el = await page(SignUp, ['Google'], { external: '1' });
    expect(el.textContent).toContain('gina@x.dev');
    expect(el.querySelector('input[type=password], input[type=email]')).toBeNull();
  });
});
