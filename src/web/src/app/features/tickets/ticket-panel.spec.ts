import { DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { TicketPanel } from './ticket-panel';
import { Ticket } from './tickets.api';

const ticket = (permissions: string[]): Ticket => ({
  id: 't1', key: 'MA-7', projectId: 'p1', projectKey: 'MA', projectName: 'Mobile app', isArchived: false, type: 'Story',
  title: 'Payment API integration', description: '<p>Use the <b>new</b> API</p>', statusId: 's1', assigneeUserId: 'u1',
  priority: 'High', points: 5, hours: 12, labels: ['payments'], dueDate: null, steps: null, expected: null, actual: null,
  environment: null, severity: null, blockedReason: null, blockedAt: null, blockedBy: null, createdAt: '2026-12-18T10:00:00Z', parent: null,
  subTasks: [{ id: 't2', key: 'MA-8', title: 'Webhook', statusId: 's2', assigneeUserId: null }],
  statuses: [
    { id: 's1', name: 'To do', category: 'ToDo', position: 0, wipLimit: null },
    { id: 's2', name: 'In progress', category: 'InProgress', position: 1, wipLimit: null },
  ],
  people: [{ userId: 'u1', name: 'Asha K' }],
  fields: null, customFields: [],
  permissions,
});

describe('TicketPanel', () => {
  const flush = () => new Promise((r) => setTimeout(r));

  async function render(permissions: string[]) {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: DIALOG_DATA, useValue: { key: 'MA-7' } },
        { provide: DialogRef, useValue: { close: vi.fn() } },
      ],
    });
    TestBed.inject(AuthService).me.set({ userId: 'u1', name: 'Asha K', email: 'a@x.dev', orgId: 'o', orgName: 'Acme', orgRole: 'Member', permissions: [] });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(TicketPanel);
    fixture.detectChanges();
    await flush();
    http.expectOne('/api/tickets/MA-7').flush(ticket(permissions));
    await flush();
    http.expectOne('/api/tickets/t1/activity').flush([{ id: 'a1', actorName: 'Asha K', kind: 'Created', changes: [], at: '2026-12-18T10:00:00Z' }]);
    await flush();
    fixture.detectChanges();
    return { fixture, el: fixture.nativeElement as HTMLElement, http };
  }

  it('shows the ticket and saves a status change', async () => {
    const { el, http } = await render(['project.view', 'ticket.edit', 'ticket.transition.own', 'ticket.assign.self']);
    expect(el.textContent).toContain('MA-7 · Story');
    expect(el.querySelector<HTMLInputElement>('input[aria-label=Title]')!.value).toBe('Payment API integration');
    expect(el.textContent).toContain('MA-8');
    expect(el.textContent).toContain('created this ticket');

    const status = el.querySelectorAll<HTMLSelectElement>('select')[0];
    expect(status.disabled).toBe(false); // assigned to me + transition.own
    status.value = 's2';
    status.dispatchEvent(new Event('change'));
    const patch = http.expectOne((r) => r.method === 'PATCH' && r.url === '/api/tickets/t1');
    expect(patch.request.body).toEqual({ statusId: 's2' });
  });

  it('is read-only for a Viewer', async () => {
    const { el } = await render(['project.view']);
    expect(el.querySelector<HTMLInputElement>('input[aria-label=Title]')!.disabled).toBe(true);
    expect(Array.from(el.querySelectorAll('select')).every((s) => s.disabled)).toBe(true);
    expect(el.querySelector('app-rich-text')).toBeNull();
    expect(el.querySelector('.rendered')!.innerHTML).toContain('<b>new</b>');
  });
});
