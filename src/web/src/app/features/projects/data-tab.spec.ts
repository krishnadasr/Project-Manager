import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { DataTab } from './data-tab';

describe('DataTab', () => {
  it('shows the suggested field of each column and sends a changed mapping', async () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(DataTab);
    fixture.componentRef.setInput('projectId', 'p1');
    const el = fixture.nativeElement as HTMLElement;
    const settle = async () => {
      await new Promise((r) => setTimeout(r));
      fixture.detectChanges();
    };
    fixture.detectChanges();

    const file = el.querySelector<HTMLInputElement>('input[type=file]')!;
    Object.defineProperty(file, 'files', { value: [new File(['Due,Summary\n'], 'a.csv')] });
    file.dispatchEvent(new Event('change'));
    await settle();
    const preview = { headers: ['Due', 'Summary'], mapping: ['dueDate', 'title'], fields: [{ key: 'title', label: 'Title' }, { key: 'dueDate', label: 'Due date' }], total: 1, ready: 1, errorCount: 0, errors: [], warnings: [], warningCount: 0, sample: [] };
    http.expectOne('/api/projects/p1/imports/preview').flush(preview);
    await settle();

    const selects = [...el.querySelectorAll<HTMLSelectElement>('.map select')];
    expect(selects.map((s) => s.value)).toEqual(['dueDate', 'title']);

    selects[0].value = '';
    selects[0].dispatchEvent(new Event('change'));
    [...el.querySelectorAll('button')].find((b) => b.textContent!.includes('Check the rows'))!.click();
    await settle();
    expect(http.expectOne('/api/projects/p1/imports/preview').request.body.mapping).toEqual([null, 'title']);
  });
});
