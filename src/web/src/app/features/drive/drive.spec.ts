import { HttpErrorResponse, provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Attachments, uploadError } from './attachments';
import { MAX_FILE_BYTES, fileKind, fileSize } from './drive.api';

describe('Drive', () => {
  it('shows sizes, types and the quota message (main)', () => {
    expect(fileSize(2 * 1024 * 1024)).toBe('2 MB');
    expect(fileSize(2_516_582)).toBe('2.4 MB');
    expect(fileKind('Checkout.PNG')).toBe('Image');
    const quota = new HttpErrorResponse({
      status: 413,
      error: { title: 'Not enough storage left for this file.', detail: 'Your organization has used 2047 MB of 2048 MB.' },
    });
    expect(uploadError(quota)).toBe(
      'Not enough storage left for this file. Your organization has used 2047 MB of 2048 MB. Empty the trash or ask an admin to upgrade.',
    );
  });

  it('keeps a 25 MB file and refuses 25 MB + 1 byte before any upload (edge)', () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const fixture = TestBed.createComponent(Attachments);
    fixture.componentRef.setInput('projectId', 'p1');
    const sized = (name: string, size: number) => {
      const f = new File([], name);
      Object.defineProperty(f, 'size', { value: size });
      return f;
    };
    fixture.componentInstance.add([sized('ok.zip', MAX_FILE_BYTES), sized('big.zip', MAX_FILE_BYTES + 1)]);
    expect(fixture.componentInstance.staged().map((f) => f.name)).toEqual(['ok.zip']);
  });

  it('Week 11: attaches a Drive file by link from the picker, leaving out files already here', async () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(Attachments);
    const file = (id: string, name: string) => ({ id, name, folderId: null, deletedAt: null, image: false, preview: true, usedIn: [] });
    fixture.componentRef.setInput('projectId', 'p1');
    fixture.componentRef.setInput('ticketId', 't1');
    fixture.componentRef.setInput('canAdd', true);
    fixture.componentRef.setInput('files', [{ file: file('f0', 'here.pdf'), commentId: null }]);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const changed = vi.fn();
    fixture.componentInstance.changed.subscribe(changed);
    [...el.querySelectorAll('button')].find((b) => b.textContent!.includes('From Drive'))!.click();
    http.expectOne('/api/projects/p1/drive').flush({ folders: [], files: [file('f0', 'here.pdf'), file('f1', 'spec.pdf'), { ...file('f2', 'old.pdf'), deletedAt: '2026-12-01' }], storage: {} });
    await new Promise((r) => setTimeout(r));
    fixture.detectChanges();
    const rows = [...el.querySelectorAll('.picker li button')];
    expect(rows.map((b) => b.textContent)).toEqual([expect.stringContaining('spec.pdf')]);
    (rows[0] as HTMLButtonElement).click();
    const req = http.expectOne('/api/projects/p1/tickets/t1/attachments/from-drive');
    expect(req.request.body).toEqual({ fileId: 'f1' });
    req.flush(file('f1', 'spec.pdf'));
    await new Promise((r) => setTimeout(r));
    expect(changed).toHaveBeenCalled();
  });
});
