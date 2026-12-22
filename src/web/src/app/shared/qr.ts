/** Per version 1-10 at level L: data bytes, error-correction bytes per block, blocks. */
const VERSIONS = [
  [19, 7, 1], [34, 10, 1], [55, 15, 1], [80, 20, 1], [108, 26, 1],
  [136, 18, 2], [156, 20, 2], [194, 24, 2], [232, 30, 2], [274, 18, 4],
] as const;
/** Centres of the alignment squares per version. */
const ALIGN = [[], [6, 18], [6, 22], [6, 26], [6, 30], [6, 34], [6, 22, 38], [6, 24, 42], [6, 26, 46], [6, 28, 50]];

/** GF(256) powers and logs (polynomial 0x11d). */
const EXP: number[] = [];
const LOG: number[] = [];
for (let i = 0, x = 1; i < 255; i++) {
  EXP[i] = x;
  LOG[x] = i;
  x = x < 128 ? x * 2 : (x * 2) ^ 0x11d;
}
const times = (a: number, b: number) => (a && b ? EXP[(LOG[a] + LOG[b]) % 255] : 0);

/** Reed-Solomon error-correction bytes. */
function errorBytes(data: number[], count: number): number[] {
  let gen = [1];
  for (let i = 0; i < count; i++) gen = [...gen, 0].map((c, j) => c ^ times(gen[j - 1] ?? 0, EXP[i]));
  const rest = [...data, ...new Array<number>(count).fill(0)];
  for (let i = 0; i < data.length; i++) {
    const f = rest[i];
    gen.forEach((g, j) => (rest[i + j] ^= times(g, f)));
  }
  return rest.slice(data.length);
}

/** Appends the BCH check bits of the format and version fields. */
function withCheck(value: number, poly: number, bits: number): number {
  let r = value << bits;
  while (r >= 1 << bits) r ^= poly << (Math.floor(Math.log2(r)) - bits);
  return (value << bits) | r;
}

/**
 * QR code of a text as rows of dark/light modules (byte mode, level L), or null when it is longer than 271 bytes.
 * Our own few lines instead of a new dependency; checked against a reference encoder in qr.spec.ts.
 * shortcut: always mask 0 and no version above 10, enough for sign-in links; score the masks if a scanner ever struggles.
 * @param text What to encode.
 */
export function qrCode(text: string): boolean[][] | null {
  const bytes = [...new TextEncoder().encode(text)];
  const v = VERSIONS.findIndex(([size], i) => bytes.length <= size - (i === 9 ? 3 : 2)) + 1;
  if (!v) return null;
  const [size, ec, blocks] = VERSIONS[v - 1];

  // Mode 4 (bytes), length, data, terminator, padding.
  let bits = '0100' + bytes.length.toString(2).padStart(v === 10 ? 16 : 8, '0') + bytes.map((b) => b.toString(2).padStart(8, '0')).join('') + '0000';
  bits = bits.padEnd(Math.ceil(bits.length / 8) * 8, '0').slice(0, size * 8);
  const data = bits.match(/.{8}/g)!.map((b) => parseInt(b, 2));
  for (let i = 0; data.length < size; i++) data.push(i % 2 ? 0x11 : 0xec);

  // Blocks (the later ones may hold one byte more), interleaved.
  const short = Math.floor(size / blocks);
  const longFrom = blocks - (size % blocks);
  const parts: number[][] = [];
  for (let b = 0, at = 0; b < blocks; b++) {
    const len = short + (b >= longFrom ? 1 : 0);
    parts.push(data.slice(at, (at += len)));
  }
  const checks = parts.map((p) => errorBytes(p, ec));
  const stream: number[] = [];
  for (let i = 0; i <= short; i++) for (const p of parts) if (i < p.length) stream.push(p[i]);
  for (let i = 0; i < ec; i++) for (const c of checks) stream.push(c[i]);

  const n = 17 + 4 * v;
  const grid: (boolean | null)[][] = Array.from({ length: n }, () => new Array<boolean | null>(n).fill(null));
  const square = (row: number, col: number, r: number, dark: (d: number) => boolean) => {
    for (let y = -r; y <= r; y++)
      for (let x = -r; x <= r; x++) if (grid[row + y] && col + x >= 0 && col + x < n) grid[row + y][col + x] = dark(Math.max(Math.abs(x), Math.abs(y)));
  };
  for (const [r, c] of [[3, 3], [3, n - 4], [n - 4, 3]]) square(r, c, 4, (d) => d !== 2 && d !== 4);
  for (let i = 8; i < n - 8; i++) grid[6][i] = grid[i][6] = i % 2 === 0;
  for (const r of ALIGN[v - 1]) for (const c of ALIGN[v - 1]) if (Math.min(r, c) > 6 || (Math.max(r, c) > 6 && Math.max(r, c) < n - 7)) square(r, c, 2, (d) => d !== 1);

  const format = withCheck(0b01000, 0b10100110111, 10) ^ 0b101010000010010; // Level L, mask 0.
  for (let i = 0; i < 15; i++) {
    const on = ((format >> i) & 1) === 1;
    grid[i < 6 ? i : i < 8 ? i + 1 : n - 15 + i][8] = on;
    grid[8][i < 8 ? n - 1 - i : i === 8 ? 7 : 14 - i] = on;
  }
  grid[n - 8][8] = true;
  if (v >= 7) {
    const version = withCheck(v, 0b1111100100101, 12);
    for (let i = 0; i < 18; i++) {
      const [a, b] = [Math.floor(i / 3), n - 11 + (i % 3)];
      grid[a][b] = grid[b][a] = ((version >> i) & 1) === 1;
    }
  }

  // Data runs in two-column strips from the bottom right, up and down in turn, skipping the timing column.
  let bit = 0;
  for (let right = n - 1, up = true; right > 0; right -= 2, up = !up) {
    if (right === 6) right--;
    for (let k = 0; k < n; k++) {
      const row = up ? n - 1 - k : k;
      for (const col of [right, right - 1]) {
        if (grid[row][col] !== null) continue;
        const on = (((stream[bit >> 3] ?? 0) >> (7 - (bit & 7))) & 1) === 1;
        grid[row][col] = on !== ((row + col) % 2 === 0);
        bit++;
      }
    }
  }
  return grid as boolean[][];
}
