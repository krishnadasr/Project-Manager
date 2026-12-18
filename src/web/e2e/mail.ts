import { readFileSync, readdirSync } from 'node:fs';
import { join } from 'node:path';

/** Folder the API writes dev emails to (E2E_MAIL_DIR). */
const DIR = process.env['E2E_MAIL_DIR'] ?? '';

/**
 * Waits for the newest dev email to `to` and returns its first link.
 * @param to Recipient address.
 * @param timeoutMs How long to wait, in ms.
 */
export async function lastLink(to: string, timeoutMs = 15_000): Promise<string> {
  const until = Date.now() + timeoutMs;
  while (Date.now() < until) {
    const files = readdirSync(DIR).filter((f) => f.endsWith('.txt')).sort().reverse();
    for (const f of files) {
      const text = readFileSync(join(DIR, f), 'utf8');
      if (text.startsWith(`To: ${to}\n`)) {
        const m = text.match(/https?:\/\/\S+/);
        if (m) return m[0];
      }
    }
    await new Promise((r) => setTimeout(r, 300));
  }
  throw new Error(`No email to ${to} in ${DIR}`);
}
