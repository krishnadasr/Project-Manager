import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Type } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { LabelsTab } from '../projects/labels-tab';
import { LabelPicker } from './labels';

const flush = () => new Promise((r) => setTimeout(r));
const LIST = [{ name: 'ios', tickets: 3 }, { name: 'payments', tickets: 0 }];

function render<T>(type: Type<T>, inputs: Record<string, unknown>) {
  TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
  const fixture = TestBed.createComponent(type);
  for (const [k, v] of Object.entries(inputs)) fixture.componentRef.setInput(k, v);
  fixture.detectChanges();
  const settle = async () => { await flush(); fixture.detectChanges(); await flush(); };
  return { fixture, el: fixture.nativeElement as HTMLElement, http: TestBed.inject(HttpTestingController), settle };
}

describe('Labels', () => {
  afterEach(() => document.querySelectorAll('.cdk-overlay-container').forEach((x) => x.remove()));

  it('settings: adds a label and lets its tickets get another one on delete', async () => {
    const { el, http, settle } = render(LabelsTab, { projectId: 'p1', canEdit: true });
    const url = '/api/projects/p1/labels';
    await flush();
    http.expectOne(url).flush(LIST);
    await settle();
    expect(el.textContent).toContain('3 tickets');

    const box = el.querySelector<HTMLInputElement>('[aria-label="New label"]')!;
    box.value = 'Android';
    el.querySelector('form')!.dispatchEvent(new Event('submit'));
    const add = http.expectOne({ method: 'POST', url });
    expect(add.request.body).toEqual({ name: 'Android' });
    add.flush({});
    await settle();
    http.expectOne({ method: 'GET', url }).flush(LIST);
    await settle();

    el.querySelector<HTMLButtonElement>('[aria-label="Delete ios"]')!.click();
    await settle();
    const select = document.querySelector<HTMLSelectElement>('app-ask-dialog select')!;
    select.value = 'payments';
    select.dispatchEvent(new Event('change'));
    document.querySelector('app-ask-dialog form')!.dispatchEvent(new Event('submit'));
    await settle();
    const del = http.expectOne((r) => r.method === 'DELETE');
    expect(del.request.params.get('name') + '>' + del.request.params.get('replaceWith')).toBe('ios>payments');
  });

  it('settings: read-only without the right to edit', async () => {
    const { el, http, settle } = render(LabelsTab, { projectId: 'p1', canEdit: false });
    await flush();
    http.expectOne('/api/projects/p1/labels').flush(LIST);
    await settle();
    expect(el.textContent).toContain('payments');
    expect(el.querySelector('button, input')).toBeNull();
  });

  it('picker: offers the project labels, takes a new one, and emits once in the click that closes it', async () => {
    const { fixture, el, http, settle } = render(LabelPicker, { projectId: 'p1', value: ['ios'] });
    const seen: string[][] = [];
    fixture.componentInstance.changed.subscribe((v) => seen.push(v));
    el.querySelector('button')!.click();
    await settle();
    http.expectOne('/api/projects/p1/labels').flush(LIST);
    await settle();
    const panel = document.querySelector('fieldset.panel')!;
    expect([...panel.querySelectorAll('label')].map((l) => l.textContent!.trim())).toEqual(['ios', 'payments']);
    panel.querySelectorAll<HTMLInputElement>('input[type=checkbox]')[1].click();
    const find = panel.querySelector<HTMLInputElement>('.find')!;
    find.value = 'Urgent';
    find.dispatchEvent(new Event('input'));
    find.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' }));
    expect(seen).toEqual([]);
    document.body.click();
    expect(seen).toEqual([['ios', 'payments', 'urgent']]); // at once: a click on "Create" right away keeps them
    await settle();
    expect(seen.length).toBe(1);
  });
});
