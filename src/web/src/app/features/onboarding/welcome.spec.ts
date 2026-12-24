import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { emailsOf, Welcome } from './welcome';

describe('Welcome', () => {
  it('splits pasted addresses and drops doubles', () => {
    expect(emailsOf(' Maya@x.dev, leo@x.dev;maya@x.dev\nira@x.dev ')).toEqual(['maya@x.dev', 'leo@x.dev', 'ira@x.dev']);
  });

  it('keeps the addresses that could not be invited, with the reason', async () => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        { provide: AuthService, useValue: { me: () => ({ setupOpen: true }), can: () => true, load: () => Promise.resolve() } },
      ],
    });
    const http = TestBed.inject(HttpTestingController);
    const f = TestBed.createComponent(Welcome);
    f.componentRef.setInput('step', '2');
    f.detectChanges();
    const el = f.nativeElement as HTMLElement;
    expect(el.textContent).toContain('Step 2 of 4');

    const box = el.querySelector('textarea')!;
    box.value = 'a@x.dev, b@x.dev';
    box.dispatchEvent(new Event('input'));
    el.querySelector('form')!.dispatchEvent(new Event('submit'));
    http.expectOne((r) => r.url === '/api/org/invites' && (r.body as { email: string }).email === 'a@x.dev').flush({});
    await new Promise((r) => setTimeout(r));
    http.expectOne((r) => r.url === '/api/org/invites').flush({ title: 'Already a member.' }, { status: 409, statusText: 'Conflict' });
    await new Promise((r) => setTimeout(r));
    f.detectChanges();
    expect(el.querySelector('textarea')!.value).toBe('b@x.dev');
    expect(el.textContent).toContain('b@x.dev: Already a member.');
    expect(el.textContent).toContain('Invited: a@x.dev');
  });
});
