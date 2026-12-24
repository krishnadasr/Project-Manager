/**
 * Test-only QR reader (byte mode, level L, versions 1-10), written from ISO/IEC 18004 and sharing no code with qr.ts,
 * so a mistake in the encoder cannot hide in the reader. Not a camera reader: it takes clean modules.
 */

/** Level L per version: [data codewords per block of group 1, blocks in group 1, blocks in group 2 (one codeword longer), check codewords per block]. */
const BLOCKS = [
  [19, 1, 0, 7], [34, 1, 0, 10], [55, 1, 0, 15], [80, 1, 0, 20], [108, 1, 0, 26],
  [68, 2, 0, 18], [78, 2, 0, 20], [97, 2, 0, 24], [116, 2, 0, 30], [68, 2, 2, 18],
];
/** Alignment pattern centres (Annex E). */
const CENTRES = [[], [6, 18], [6, 22], [6, 26], [6, 30], [6, 34], [6, 22, 38], [6, 24, 42], [6, 26, 46], [6, 28, 50]];
/** The eight mask patterns: true = the module was flipped. */
const MASKS: ((r: number, c: number) => boolean)[] = [
  (r, c) => (r + c) % 2 === 0,
  (r) => r % 2 === 0,
  (_, c) => c % 3 === 0,
  (r, c) => (r + c) % 3 === 0,
  (r, c) => (Math.floor(r / 2) + Math.floor(c / 3)) % 2 === 0,
  (r, c) => ((r * c) % 2) + ((r * c) % 3) === 0,
  (r, c) => (((r * c) % 2) + ((r * c) % 3)) % 2 === 0,
  (r, c) => (((r + c) % 2) + ((r * c) % 3)) % 2 === 0,
];

/** GF(256) product, bit by bit. */
function mul(a: number, b: number): number {
  let p = 0;
  for (; b; b >>= 1) {
    if (b & 1) p ^= a;
    a = a & 0x80 ? ((a << 1) ^ 0x11d) & 0xff : a << 1;
  }
  return p;
}

/** Remainder of a BCH code word: 0 when it is undamaged. */
function bch(word: number, generator: number): number {
  const top = 31 - Math.clz32(generator);
  for (let i = 31 - Math.clz32(word); word && i >= top; i = 31 - Math.clz32(word)) word ^= generator << (i - top);
  return word;
}

/** True for finder, separator, format, version, timing and alignment modules (no data there). */
function reserved(r: number, c: number, n: number, version: number): boolean {
  if (r === 6 || c === 6) return true;
  if ((r < 9 && c < 9) || (r < 9 && c >= n - 8) || (r >= n - 8 && c < 9)) return true;
  if (version >= 7 && ((r < 6 && c >= n - 11) || (c < 6 && r >= n - 11))) return true;
  const last = n - 7;
  return CENTRES[version - 1].some((y) =>
    CENTRES[version - 1].some((x) => !((y === 6 && x === 6) || (y === 6 && x === last) || (y === last && x === 6)) && Math.abs(r - y) <= 2 && Math.abs(c - x) <= 2));
}

/**
 * Reads the text back. Throws on anything a phone could stumble over: damaged format, version or error-correction bits.
 * @param m Rows of modules, true = dark, without the quiet zone.
 */
export function readQr(m: boolean[][]): string {
  const n = m.length;
  const version = (n - 17) / 4;
  const bit = (r: number, c: number) => (m[r][c] ? 1 : 0);
  const word = (cells: [number, number][]) => cells.reduce((v, [r, c]) => (v << 1) | bit(r, c), 0);

  // Finder patterns and the timing lines.
  for (const [y, x] of [[0, 0], [0, n - 7], [n - 7, 0]])
    for (let r = 0; r < 7; r++)
      for (let c = 0; c < 7; c++) {
        const ring = Math.max(Math.abs(r - 3), Math.abs(c - 3));
        if (m[y + r][x + c] !== (ring !== 2)) throw new Error('finder');
      }
  for (let i = 8; i < n - 8; i++) if (bit(6, i) !== 1 - (i % 2) || bit(i, 6) !== 1 - (i % 2)) throw new Error('timing');

  // Format information, most significant bit first: around the top-left finder, and its copy.
  const near: [number, number][] = [[8, 0], [8, 1], [8, 2], [8, 3], [8, 4], [8, 5], [8, 7], [8, 8], [7, 8], [5, 8], [4, 8], [3, 8], [2, 8], [1, 8], [0, 8]];
  const far: [number, number][] = [...Array.from({ length: 7 }, (_, i): [number, number] => [n - 1 - i, 8]), ...Array.from({ length: 8 }, (_, i): [number, number] => [8, n - 8 + i])];
  const format = word(near) ^ 0x5412;
  if (format !== (word(far) ^ 0x5412) || bch(format, 0x537)) throw new Error('format');
  if (format >> 13 !== 1) throw new Error('not level L');
  if (!m[n - 8][8]) throw new Error('dark module');
  const mask = MASKS[(format >> 10) & 7];

  if (version >= 7) {
    const six = Array.from({ length: 18 }, (_, i) => 17 - i);
    const right = word(six.map((i) => [Math.floor(i / 3), n - 11 + (i % 3)]));
    const below = word(six.map((i) => [n - 11 + (i % 3), Math.floor(i / 3)]));
    if (right !== below || bch(right, 0x1f25) || right >> 12 !== version) throw new Error('version');
  }

  // Codewords, two columns at a time from the right, alternately up and down.
  const bits: number[] = [];
  const columns = Array.from({ length: n }, (_, i) => n - 1 - i).filter((c) => c !== 6);
  for (let i = 0; i < columns.length; i += 2)
    for (let k = 0; k < n; k++) {
      const r = (i / 2) % 2 ? k : n - 1 - k;
      for (const c of [columns[i], columns[i + 1]]) if (!reserved(r, c, n, version)) bits.push(bit(r, c) ^ (mask(r, c) ? 1 : 0));
    }
  const byte = (i: number) => parseInt(bits.slice(i * 8, i * 8 + 8).join(''), 2);

  // Undo the interleaving, then check every block's error correction.
  const [len, ones, twos, check] = BLOCKS[version - 1];
  const blocks = Array.from({ length: ones + twos }, (_, b) => ({ size: len + (b >= ones ? 1 : 0), all: [] as number[] }));
  let at = 0;
  for (let i = 0; i <= len; i++) for (const b of blocks) if (i < b.size) b.all.push(byte(at++));
  for (let i = 0; i < check; i++) for (const b of blocks) b.all.push(byte(at++));
  for (const b of blocks)
    for (let i = 0, root = 1; i < check; i++, root = mul(root, 2)) if (b.all.reduce((v, x) => mul(v, root) ^ x, 0)) throw new Error('error correction');

  const data = blocks.flatMap((b) => b.all.slice(0, b.size)).map((b) => b.toString(2).padStart(8, '0')).join('');
  if (data.slice(0, 4) !== '0100') throw new Error('not byte mode');
  const wide = version > 9 ? 16 : 8;
  const count = parseInt(data.slice(4, 4 + wide), 2);
  const text = Array.from({ length: count }, (_, i) => parseInt(data.slice(4 + wide + i * 8, 12 + wide + i * 8), 2));
  return new TextDecoder('utf-8', { fatal: true }).decode(Uint8Array.from(text));
}
