import { TestBed } from '@angular/core/testing';
import { readQr } from '../../shared/testing/qr-decode';
import { SecurityApi } from './security.api';
import { TwoFactorSetup } from './two-factor-setup';

describe('TwoFactorSetup', () => {
  const show = async (uri: string) => {
    TestBed.configureTestingModule({ providers: [{ provide: SecurityApi, useValue: { setup: () => Promise.resolve({ key: 'JBSWY3DPEHPK3PXP', uri }) } }] });
    const f = TestBed.createComponent(TwoFactorSetup);
    await f.whenStable();
    f.detectChanges();
    return f.nativeElement as HTMLElement;
  };

  it('draws a code that reads back as the sign-in link, with the key beside it', async () => {
    const uri = 'otpauth://totp/Product:asha%40acme.dev?secret=JBSWY3DPEHPK3PXP&issuer=Product&digits=6';
    const el = await show(uri);
    const size = Number(el.querySelector('svg')!.getAttribute('viewBox')!.split(' ')[2]) - 8;
    const grid = Array.from({ length: size }, () => new Array<boolean>(size).fill(false));
    for (const [, x, y] of el.querySelector('path')!.getAttribute('d')!.matchAll(/M(\d+) (\d+)/g)) grid[+y - 4][+x - 4] = true;
    expect(readQr(grid)).toBe(uri);
    expect(el.querySelector('code')!.textContent).toBe('JBSWY3DPEHPK3PXP');
  });

  it('still shows the key when the link is too long for a code', async () => {
    const el = await show('otpauth://totp/' + 'x'.repeat(300));
    expect(el.querySelector('svg')).toBeNull();
    expect(el.querySelector('code')!.textContent).toBe('JBSWY3DPEHPK3PXP');
  });
});
