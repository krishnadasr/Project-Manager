import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { GitStatus } from './git.api';
import { IntegrationsTab } from './integrations-tab';

const status = (extra: Partial<GitStatus> = {}): GitStatus => ({
  provider: 'GitHub',
  configured: true,
  canManage: true,
  installations: [{ installationId: 1, account: 'acme' }],
  repos: [{ id: 'r1', fullName: 'acme/app', url: 'https://github.com/acme/app' }],
  automation: { prOpened: true, prMerged: true, branchCreated: false },
  ...extra,
});

describe('IntegrationsTab', () => {
  async function render(data: GitStatus) {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(IntegrationsTab);
    fixture.componentRef.setInput('projectId', 'p1');
    fixture.detectChanges();
    http.expectOne('/api/projects/p1/integrations/github').flush(data);
    await new Promise((r) => setTimeout(r));
    fixture.detectChanges();
    return { el: fixture.nativeElement as HTMLElement, http, fixture };
  }

  it('lets a PM see linked repos and save a rule (main)', async () => {
    const { el, http, fixture } = await render(status());
    expect(el.textContent).toContain('acme/app');
    expect(el.textContent).toContain('Add GitHub account');
    expect(el.textContent).toContain('GitLab');
    const boxes = el.querySelectorAll<HTMLInputElement>('input[type=checkbox]');
    expect([...boxes].map((b) => b.checked)).toEqual([true, true, false]);

    boxes[2].checked = true;
    boxes[2].dispatchEvent(new Event('change'));
    const req = http.expectOne((r) => r.method === 'PUT' && r.url === '/api/projects/p1/integrations/github/automation');
    expect(req.request.body).toEqual({ prOpened: true, prMerged: true, branchCreated: true });
    req.flush(req.request.body);
    await new Promise((r) => setTimeout(r));
    fixture.detectChanges();
  });

  it('gives a Developer no connect button and read-only rules (edge)', async () => {
    const { el } = await render(status({ canManage: false }));
    expect(el.textContent).not.toContain('Connect GitHub');
    expect(el.textContent).not.toContain('Add GitHub account');
    expect(el.querySelector('[aria-label^="Unlink"]')).toBeNull();
    expect([...el.querySelectorAll<HTMLInputElement>('input[type=checkbox]')].every((b) => b.disabled)).toBe(true);
  });
});
