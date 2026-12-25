import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';
import { provideRouter } from '@angular/router';
import { Toasts } from '../../shared/ui/toast';
import { CreateTicket } from './create-ticket';
import { TicketsApi } from './tickets.api';

/**
 * Creates a ticket from a board that shows sprint "s"; returns the toast.
 * @param mayPlan True when the user may plan sprints.
 */
async function createOnBoard(mayPlan: boolean): Promise<string> {
  const closed: unknown[] = [];
  TestBed.configureTestingModule({
    providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([]), { provide: DIALOG_DATA, useValue: { projectId: 'p', statusId: 'doing' } }, { provide: DialogRef, useValue: { close: (k: unknown) => closed.push(k) } }],
  });
  TestBed.inject(TicketsApi).board.set({ projectId: 'p', sprintId: 's' });
  const http = TestBed.inject(HttpTestingController);
  const said: string[] = [];
  TestBed.inject(Toasts).show = (m: string) => void said.push(m);
  const f = TestBed.createComponent(CreateTicket);
  const tick = async () => { await new Promise((r) => setTimeout(r)); f.detectChanges(); };
  const c = f.componentInstance as unknown as { form: { controls: { title: { setValue(v: string): void } } }; create(): Promise<void> };
  f.detectChanges();
  http.expectOne((r) => r.url === '/api/projects').flush([{ id: 'p', name: 'P', key: 'P', permissions: ['ticket.create'] }]);
  await tick();
  http.expectOne('/api/projects/p').flush({ id: 'p', statuses: [{ id: 'doing', name: 'Doing' }] });
  http.expectOne('/api/projects/p/members').flush([]);
  await tick();
  http.match('/api/projects/p/fields').forEach((r) => r.flush({ fields: [] }));
  await tick();
  c.form.controls.title.setValue('New one');
  const saving = c.create();
  http.expectOne('/api/projects/p/tickets').flush({ id: 't', key: 'P-1' });
  await tick();
  const plan = http.expectOne('/api/tickets/t');
  expect(plan.request.body).toEqual({ sprintId: 's' });
  plan.flush(mayPlan ? {} : { title: 'No' }, mayPlan ? {} : { status: 403, statusText: 'Forbidden' });
  await saving;
  expect(closed).toEqual(['P-1']);
  expect(TestBed.inject(TicketsApi).created()).toBe(1); // open lists reload
  return said.join();
}

describe('create ticket', () => {
  it('main: a ticket added on a sprint board joins that sprint', async () => {
    expect(await createOnBoard(true)).toBe('P-1 created.');
  });

  it('edge: without the right to plan sprints the ticket is kept and the message says where it is', async () => {
    expect(await createOnBoard(false)).toContain('created in the backlog');
  });
});
