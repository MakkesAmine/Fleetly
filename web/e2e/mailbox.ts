import { APIRequestContext, expect, Page, request } from '@playwright/test';

/** Where the application under test drops its e-mails: the Mailpit of docker-compose.yml. */
const MAILBOX = process.env['MAILBOX_URL'] ?? 'http://127.0.0.1:8025';

async function lastTo(box: APIRequestContext, address: string, words: RegExp): Promise<string> {
  const query = encodeURIComponent(`to:"${address}"`);
  const list = await box.get(`${MAILBOX}/api/v1/search?query=${query}&limit=20`);
  if (!list.ok()) return '';
  // The newest first
  for (const { ID } of (await list.json()).messages as { ID: string }[]) {
    const mail = await (await box.get(`${MAILBOX}/api/v1/message/${ID}`)).json();
    const found = `${mail.Subject}\n${mail.Text}`.match(words);
    if (found) return found[1] ?? found[0];
  }
  return '';
}

/** Waits for an e-mail to this address, and gives the part of it that matches. */
export async function emailed(address: string, words: RegExp): Promise<string> {
  const box = await request.newContext();
  try {
    let found = '';
    await expect
      .poll(async () => (found = await lastTo(box, address, words)), {
        message: `an e-mail to ${address} with ${words}`,
        timeout: 20_000,
      })
      .not.toBe('');
    return found;
  } finally {
    await box.dispose();
  }
}

/** The step between a new account and the rest: the code received by e-mail. */
export async function confirmAddress(page: Page, address: string): Promise<void> {
  const field = page.getByLabel('Code received by email');
  await expect(field).toBeVisible();
  await field.fill(await emailed(address, /\b(\d{3}\s?\d{3})\b/));
  await page.getByRole('button', { name: 'Confirm my address' }).click();
  await expect(field).toHaveCount(0);
}
