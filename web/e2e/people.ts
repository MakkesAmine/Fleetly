import AxeBuilder from '@axe-core/playwright';
import { expect, Page, test } from '@playwright/test';

/** The accounts of the demo year. Their password is the one given to Docker Compose. */
export const password = process.env['DEMO_PASSWORD'] ?? '';
export const people = {
  admin: 'admin@jasmin.example',
  employee: 'equipe@jasmin.example',
  stranger: 'admin@corail.example',
  customer: 'lina@example.test',
};

/** These tests need the synthetic year of data: without its password they are skipped, and the report says so. */
export function needsDemoData(): void {
  test.skip(!password, 'DEMO_PASSWORD is not set: the application has no demo data to try.');
  test.beforeEach(({ page }) =>
    page.addInitScript(() => localStorage.setItem('fleetly.lang', 'en')),
  );
}

export async function signIn(page: Page, email: string): Promise<void> {
  await page.goto('/sign-in');
  await page.getByLabel('Email address').fill(email);
  await page.getByLabel('Password').fill(password);
  await page.getByRole('button', { name: 'Sign in' }).click();
  await page.waitForURL((url) => !url.pathname.startsWith('/sign-in'));
}

/** Everything the page complains about: console, failed requests. */
export function complaints(page: Page): string[] {
  const found: string[] = [];
  page.on('console', (message) => message.type() === 'error' && found.push(message.text()));
  page.on('pageerror', (error) => found.push(error.message));
  page.on(
    'response',
    (answer) => answer.status() >= 400 && found.push(`${answer.status()} ${answer.url()}`),
  );
  return found;
}

export async function expectSoundPage(page: Page): Promise<void> {
  await expect(page.getByRole('heading', { level: 1 }).first()).toBeVisible();
  await expect(page.locator('.fl-loading')).toHaveCount(0);
  const { violations } = await new AxeBuilder({ page }).analyze();
  expect(violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target).join(', ')}`)).toEqual([]);
  expect(
    await page.evaluate(
      () => document.documentElement.scrollWidth - document.documentElement.clientWidth,
    ),
    'scrolls sideways',
  ).toBe(0);
}
