import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { CreateProject } from './create-project';

describe('CreateProject', () => {
  const flush = () => new Promise((r) => setTimeout(r));

  async function render() {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    TestBed.inject(AuthService).me.set({
      userId: 'u1', name: 'Asha K', email: 'asha@acme.dev', orgId: 'o', orgName: 'Acme', orgRole: 'Owner', permissions: ['project.create'],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(CreateProject);
    fixture.detectChanges();
    http.expectOne('/api/org/members').flush([{ userId: 'u1', name: 'Asha K', email: 'asha@acme.dev' }]);
    await flush();
    const el = fixture.nativeElement as HTMLElement;
    const name = el.querySelector<HTMLInputElement>('input[formcontrolname=name]')!;
    name.value = 'Mobile app';
    name.dispatchEvent(new Event('input'));
    http.expectOne((r) => r.url === '/api/projects/key-suggestion' && r.params.get('name') === 'Mobile app').flush({ key: 'MA' });
    await flush();
    fixture.detectChanges();
    return { fixture, el, http };
  }

  it('suggests a key from the name and previews ticket numbers', async () => {
    const { el } = await render();
    expect(el.querySelector<HTMLInputElement>('input[formcontrolname=key]')!.value).toBe('MA');
    expect(el.textContent).toContain('Tickets will be MA-1, MA-2');
  });

  it('previews the statuses the server will really create', async () => {
    const { fixture, el, http } = await render();
    http.expectOne('/api/projects/templates').flush([
      { template: 'Scrum', custom: true, statuses: ['Ideas', 'Building', 'Shipped'].map((name) => ({ name, category: 'ToDo' })) },
      { template: 'Blank', custom: false, statuses: [{ name: 'To do', category: 'ToDo' }] },
    ]);
    await flush();
    fixture.detectChanges();
    expect([...el.querySelectorAll('.chips .pill')].map((p) => p.textContent)).toEqual(['Ideas', 'Building', 'Shipped']);
  });

  it('shows the server message when the key is already used', async () => {
    const { fixture, el, http } = await render();
    el.querySelector('form')!.dispatchEvent(new Event('submit'));
    const req = http.expectOne((r) => r.method === 'POST' && r.url === '/api/projects');
    expect(req.request.body).toMatchObject({ name: 'Mobile app', key: 'MA', template: 'Scrum', leadUserId: 'u1', visibility: 'Org' });
    req.flush({ type: 'key-taken', title: 'The key MA is already used in your organization. Pick another.' }, { status: 409, statusText: 'Conflict' });
    await flush();
    fixture.detectChanges();
    expect(el.querySelector('[role=alert]')!.textContent).toContain('already used');
  });
});
