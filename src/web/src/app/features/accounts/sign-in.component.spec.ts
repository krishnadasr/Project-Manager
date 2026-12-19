import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { apiInterceptor } from '../../core/api/api';
import { SignIn } from './sign-in';

describe('SignIn', () => {
  let http: HttpTestingController;

  function render() {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(withInterceptors([apiInterceptor])), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(SignIn);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const type = (selector: string, value: string) => {
      const input = el.querySelector<HTMLInputElement>(selector)!;
      input.value = value;
      input.dispatchEvent(new Event('input'));
    };
    return { fixture, el, type };
  }

  const flush = () => new Promise((r) => setTimeout(r));

  it('signs in, loads the user and goes home', async () => {
    const { el, type } = render();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    type('input[type=email]', 'asha@acme.dev');
    type('input[type=password]', 'correct horse battery');
    el.querySelector('form')!.dispatchEvent(new Event('submit'));

    const signIn = http.expectOne('/api/auth/signin');
    expect(signIn.request.body).toEqual({ email: 'asha@acme.dev', password: 'correct horse battery', remember: true });
    expect(signIn.request.headers.get('X-Requested-With')).toBe('XMLHttpRequest');
    signIn.flush(null, { status: 204, statusText: 'No Content' });
    await flush();
    http.expectOne('/api/auth/me').flush({ userId: 'u', name: 'Asha', email: 'asha@acme.dev', orgId: 'o', orgName: 'Acme', orgRole: 'Owner', permissions: [] });
    await flush();

    expect(navigate).toHaveBeenCalledWith('/app');
  });

  it('shows the "verify your email" message with a resend button for an unverified account', async () => {
    const { fixture, el, type } = render();
    type('input[type=email]', 'ravi@acme.dev');
    type('input[type=password]', 'correct horse battery');
    el.querySelector('form')!.dispatchEvent(new Event('submit'));

    http
      .expectOne('/api/auth/signin')
      .flush({ type: 'email-not-verified', title: 'Verify your email first. We can send the link again.' }, { status: 403, statusText: 'Forbidden' });
    await flush();
    fixture.detectChanges();

    expect(el.querySelector('[role=alert]')!.textContent).toContain('Verify your email first');
    expect(el.querySelector('[role=alert] button')!.textContent).toContain('Resend email');
  });
});
