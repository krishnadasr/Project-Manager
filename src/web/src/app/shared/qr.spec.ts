import { qrCode } from './qr';

/** Order-sensitive checksum of the modules. */
const sum = (m: boolean[][]) => m.flat().reduce((h, d) => (h * 31 + (d ? 1 : 2)) >>> 0, 0);

describe('qrCode', () => {
  it('draws the same code as a reference encoder', () => {
    // Every length 1-271 was compared with qrcode-terminal once (22 Dec 2026); this pins a version 7 code (two blocks, version field).
    const m = qrCode('otpauth://totp/A:asha@acme.dev?secret=JBSWY3DPEHPK3PXPJBSWY3DPEHPK3PXP&issuer=A&digits=6&x=' + 'y'.repeat(60))!;
    expect(m.length).toBe(45);
    expect(sum(m)).toBe(3909392836);
  });

  it('gives up on a text that does not fit, so the page shows only the key', () => {
    expect(qrCode('x'.repeat(271))!.length).toBe(57);
    expect(qrCode('x'.repeat(272))).toBeNull();
  });
});
