import { TestBed } from '@angular/core/testing';
import { RichText } from './rich-text';

describe('RichText (Milestone 2: description HTML from another user)', () => {
  it('strips <script>, onerror and javascript: links before the editor shows them', async () => {
    const fixture = TestBed.createComponent(RichText);
    fixture.componentRef.setInput(
      'value',
      '<p>Hi <b>team</b></p><script>alert(1)</script><img src="x" onerror="alert(2)"><a href="javascript:alert(3)">go</a>',
    );
    fixture.detectChanges();
    await fixture.whenStable();

    const html = (fixture.nativeElement as HTMLElement).querySelector('[role="textbox"]')!.innerHTML;
    expect(html).toContain('<b>team</b>');
    expect(html).not.toContain('<script');
    expect(html).not.toContain('onerror');
    const href = (fixture.nativeElement as HTMLElement).querySelector('a')!.getAttribute('href') ?? '';
    expect(href.startsWith('javascript:')).toBe(false); // Angular prefixes it with unsafe:, which never runs
  });
});
