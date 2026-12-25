import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { ProjectSettings } from './project-settings';

describe('ProjectSettings workflow', () => {
  const flush = () => new Promise((r) => setTimeout(r));
  const status = (id: string, name: string) => ({ id, name, category: 'ToDo', wipLimit: null });
  const project = {
    id: 'p1', key: 'MA', name: 'Mobile app', timeZone: 'UTC', workingDays: [], holidays: [], sprintNamePattern: 'Sprint {n}',
    focusFactor: 0.8, estimates: 'PointsAndHours', pointScale: 'Fibonacci', permissions: ['project.settings.edit'],
    statuses: [status('s1', 'To do'), status('s2', 'Done')],
  };

  it('keeps the same name box, focused, while a status name is typed', async () => {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(ProjectSettings);
    fixture.componentRef.setInput('id', 'p1');
    fixture.componentRef.setInput('tab', 'workflow');
    document.body.append(fixture.nativeElement);
    fixture.detectChanges();
    http.match(() => true).forEach((r) => r.flush(r.request.url === '/api/projects/p1' ? project : []));
    await flush();
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    const box = () => el.querySelector<HTMLInputElement>('input[aria-label="Status 1 name"]')!;
    const first = box();
    first.focus();
    for (const text of ['R', 'Re', 'Ready']) {
      first.value = text;
      first.dispatchEvent(new Event('input'));
      fixture.detectChanges();
      expect(box()).toBe(first);
      expect(document.activeElement).toBe(first);
    }
    expect(el.querySelector('.preview')!.textContent).toContain('Ready');

    // Deleting a row still moves the right names up.
    el.querySelector<HTMLButtonElement>('button[aria-label="Delete status Ready"]')!.click();
    fixture.detectChanges();
    expect(box().value).toBe('Done');
    fixture.destroy();
  });
});
