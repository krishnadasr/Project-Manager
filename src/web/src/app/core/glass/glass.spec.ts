import { TestBed } from '@angular/core/testing';
import { GLASS_KEYS, GlassService, glassValue } from './glass.service';

describe('glass', () => {
  beforeEach(() => localStorage.clear());

  it('maps a level to the CSS variables and saves it', () => {
    const glass = TestBed.inject(GlassService);
    glass.set('cards', 75);
    glass.set('buttons', 140); // clamped
    const style = document.documentElement.style;
    expect(style.getPropertyValue('--gc')).toBe(glass.reduced ? '0' : '0.75');
    expect(style.getPropertyValue('--gbn')).toBe(glass.reduced ? '0' : '1');
    expect(localStorage.getItem(GLASS_KEYS.buttons)).toBe('100');
    glass.reset();
    expect([glass.cards(), glass.buttons()]).toEqual([60, 40]);
  });

  it('forces 0 when the user asks for reduced transparency', () => {
    expect(glassValue(60, true)).toBe(0);
    expect(glassValue(60, false)).toBe(0.6);
  });
});
