import { HttpErrorResponse, provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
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
});
