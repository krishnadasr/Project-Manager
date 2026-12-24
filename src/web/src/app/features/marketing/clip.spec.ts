import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Clip } from './clip';

describe('Clip', () => {
  let see: (visible: boolean) => void;
  const play = vi.fn(() => Promise.resolve());
  const pause = vi.fn();

  async function open(reduced: boolean): Promise<ComponentFixture<Clip>> {
    vi.stubGlobal('matchMedia', (q: string) => ({ matches: reduced && q.includes('reduced-motion'), addEventListener: () => undefined, removeEventListener: () => undefined }));
    vi.stubGlobal('IntersectionObserver', class {
      constructor(cb: (e: { isIntersecting: boolean }[]) => void) { see = (isIntersecting) => cb([{ isIntersecting }]); }
      observe(): void { /* the test calls see() */ }
      disconnect(): void { /* nothing to stop */ }
    });
    vi.spyOn(HTMLMediaElement.prototype, 'play').mockImplementation(play);
    vi.spyOn(HTMLMediaElement.prototype, 'pause').mockImplementation(pause);
    const f = TestBed.createComponent(Clip);
    f.componentRef.setInput('name', 'qa');
    f.componentRef.setInput('alt', 'QA');
    f.autoDetectChanges();
    await f.whenStable();
    return f;
  }
  const el = (f: ComponentFixture<Clip>) => f.nativeElement as HTMLElement;

  afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); play.mockClear(); pause.mockClear(); });

  it('loads the video only when it is on screen, and stops when it leaves', async () => {
    const f = await open(false);
    expect(el(f).querySelector('video')).toBeNull();
    see(true);
    await f.whenStable();
    expect(el(f).querySelector('video')?.getAttribute('src') ?? el(f).querySelector('video')?.src).toContain('/clips/qa-wide-light.webm');
    expect(play).toHaveBeenCalled();
    see(false);
    await f.whenStable();
    expect(pause).toHaveBeenCalled();
  });

  it('with reduced motion waits for the Play button', async () => {
    const f = await open(true);
    see(true);
    await f.whenStable();
    expect(el(f).querySelector('video')).toBeNull();
    const b = el(f).querySelector('button')!;
    expect(b.getAttribute('aria-label')).toBe('Play the clip');
    b.click();
    await f.whenStable();
    expect(play).toHaveBeenCalled();
    expect(b.getAttribute('aria-label')).toBe('Pause the clip');
  });

  it('stays paused when another clip is chosen', async () => {
    const f = await open(false);
    see(true);
    await f.whenStable();
    el(f).querySelector('button')!.click();
    await f.whenStable();
    play.mockClear();
    f.componentRef.setInput('name', 'drive');
    await f.whenStable();
    expect(el(f).querySelector('video')!.src).toContain('/clips/drive-wide-light.webm');
    expect(play).not.toHaveBeenCalled();
  });
});
