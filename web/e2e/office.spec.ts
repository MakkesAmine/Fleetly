import { expect, Page, test } from '@playwright/test';
import { confirmAddress } from './mailbox';
import { complaints, needsDemoData, password, people, signIn } from './people';

needsDemoData();

const day = (days: number) => new Date(Date.now() + days * 86_400_000).toISOString().slice(0, 10);

async function confirm(page: Page, name: string): Promise<void> {
  const dialog = page.getByRole('dialog').or(page.getByRole('alertdialog'));
  await dialog.getByRole('button', { name }).click();
  await expect(dialog).toHaveCount(0); // the page behind is hidden from the tests until then
}

test('a season price counts at once for the customers, until it is removed', async ({
  page,
}, info) => {
  const found = complaints(page);
  const name = `Test ${info.project.name} ${Date.now()}`;
  await signIn(page, people.stranger);
  await page.goto('/office/corail/prices');
  await page.getByRole('button', { name: 'Add a season price' }).first().click();
  const panel = page.getByRole('dialog');
  await panel.getByLabel('Name').fill(name);
  await panel.getByLabel('From', { exact: true }).fill(day(200));
  await panel.getByLabel('To', { exact: true }).fill(day(203));
  await panel.getByLabel('Price per day').fill('777');
  await panel.getByLabel('Priority').fill('99');
  await panel.getByRole('button', { name: 'Add this price' }).click();
  await expect(page.getByText(/Price added/)).toBeVisible();

  const best = async () => {
    const answer = await page.request.get(
      `/api/agencies/corail/offers?from=${day(200)}T09:00:00Z&to=${day(202)}T09:00:00Z`,
    );
    return (await answer.text()).includes('777000');
  };
  expect(await best()).toBe(true);

  const line = page.getByRole('listitem').filter({ hasText: name });
  await line.getByRole('button', { name: /Remove/ }).click();
  await confirm(page, 'Remove');
  await expect(line).toHaveCount(0);
  await expect.poll(best).toBe(false);
  expect(found).toEqual([]);
});

test('an expense is written, then removed', async ({ page }, info) => {
  const found = complaints(page);
  const note = `Test ${info.project.name} ${Date.now()}`;
  await signIn(page, people.admin);
  await page.goto('/office/jasmin/expenses');
  await page.getByLabel('Kind').selectOption('Fuel');
  await page.getByLabel('Amount').fill('45.5');
  await page.getByLabel('Note').fill(note);
  await page.getByRole('button', { name: 'Add' }).click();
  const line = page.getByRole('row').filter({ hasText: note });
  await expect(line).toContainText('45.500');
  await line.getByRole('button', { name: /Remove/ }).click();
  await confirm(page, 'Remove');
  await expect(line).toHaveCount(0);
  expect(found).toEqual([]);
});

test('an invited employee joins, sees the daily work and not the money, then leaves', async ({
  page,
  browser,
}, info) => {
  const email = `e2e-team-${info.project.name}-${Date.now()}@example.test`;
  await signIn(page, people.stranger);
  await page.goto('/office/corail/team');
  await page.getByLabel('E-mail').fill(email);
  await page.getByRole('button', { name: 'Send the invitation' }).click();
  const link = await page.locator('.link').innerText();

  const guest = await browser.newContext({
    baseURL: info.project.use.baseURL,
    viewport: info.project.use.viewport,
  });
  await guest.addInitScript(() => localStorage.setItem('fleetly.lang', 'en'));
  const theirs = await guest.newPage();
  await theirs.goto(link);
  await theirs.getByLabel('Full name').fill('New Colleague');
  await theirs.getByLabel(/^Password/).fill(password);
  await theirs.getByRole('button', { name: 'Create my account' }).click();
  await confirmAddress(theirs, email);
  await expect(theirs).toHaveURL(/\/office\/corail\/today$/);
  await expect(theirs.getByRole('link', { name: 'Fleet', exact: true })).toBeVisible();
  await expect(theirs.getByRole('link', { name: /^(Business|Agency|Dashboard)$/ })).toHaveCount(0);
  expect((await theirs.request.get('/api/office/corail/dashboard')).status()).toBe(403);

  await page.reload();
  await page
    .getByRole('listitem')
    .filter({ hasText: email })
    .getByRole('button', { name: /Remove/ })
    .click();
  await confirm(page, 'Remove');
  await expect(page.getByText(email)).toHaveCount(0);
  expect((await theirs.request.get('/api/office/corail/reservations')).status()).toBe(404);
  await guest.close();
});

test('the map follows the rented cars', async ({ page }) => {
  const found = complaints(page);
  await signIn(page, people.employee);
  await page.goto('/office/jasmin/map');
  await expect(page.getByText(/cars are moving right now, out of \d+/)).toBeVisible();
  await expect(page.locator('.maplibregl-canvas')).toBeVisible();
  await expect(page.locator('.maplibregl-marker').first()).toBeVisible();
  await page.locator('ul button').filter({ hasText: 'km/h' }).first().click();
  await expect(page.getByText(/Route of the last/)).toBeVisible();
  expect(found).toEqual([]);
});

test('contract, invoice and register can be downloaded', async ({ page }) => {
  await signIn(page, people.admin);
  await page.goto('/office/jasmin/invoices');
  const invoice = await page
    .getByRole('link', { name: /^F-\d{4}-\d{5}$/ })
    .first()
    .getAttribute('href');
  const pdf = await page.request.get(invoice!);
  expect(pdf.headers()['content-type']).toBe('application/pdf');
  expect((await pdf.body()).subarray(0, 5).toString()).toBe('%PDF-');

  const register = await page.request.get(
    (await page.getByRole('link', { name: 'Download (CSV)' }).getAttribute('href'))!,
  );
  expect(register.headers()['content-type']).toContain('text/csv');
  expect((await register.text()).split('\n').length).toBeGreaterThan(10);
});
