import { expect, test } from '@playwright/test';
import { complaints, expectSoundPage, needsDemoData, people, signIn } from './people';

needsDemoData();
test.use({ contextOptions: { reducedMotion: 'reduce' } });

test('the public pages are sound', async ({ page }) => {
  const found = complaints(page);
  for (const path of [
    '/',
    '/a/jasmin',
    '/a/corail',
    '/a/ribat',
    '/credits',
    '/a/jasmin/terms',
    '/sign-in',
    '/register',
    '/forgot-password',
    '/reset/unknown',
    '/new-agency',
    '/nowhere',
  ]) {
    await page.goto(path);
    await expectSoundPage(page);
  }
  expect(found).toEqual([]);
});

test('the pages of a customer are sound', async ({ page }) => {
  const found = complaints(page);
  await signIn(page, people.customer);
  await page.goto('/a/jasmin/me');
  await expectSoundPage(page);
  await page
    .getByRole('link', { name: /Completed/ })
    .first()
    .click();
  await expect(page.getByRole('heading', { name: 'Trip completed' })).toBeVisible();
  await expectSoundPage(page);
  await page.goto('/account');
  await expectSoundPage(page);
  expect(found).toEqual([]);
});

for (const [name, sections] of Object.entries({
  'the daily pages': [
    'today',
    'calendar',
    'reservations',
    'reservations/new',
    'alerts',
    'fleet',
    'workshop',
    'customers',
    'payments',
    'invoices',
  ],
  'the pages of the administrator': [
    'dashboard',
    'prices',
    'expenses',
    'team',
    'settings',
    'journal',
  ],
})) {
  test(`${name} are sound`, async ({ page }) => {
    const found = complaints(page);
    await signIn(page, people.admin);
    for (const section of sections) {
      await page.goto(`/office/jasmin/${section}`);
      await expectSoundPage(page);
    }
    expect(found).toEqual([]);
  });
}

test('the pages of one car, one customer and one reservation are sound', async ({ page }) => {
  const found = complaints(page);
  await signIn(page, people.admin);
  for (const [list, row] of [
    ['reservations', 'td a'],
    ['customers', 'td a'],
    ['fleet', 'li a'],
  ]) {
    await page.goto(`/office/jasmin/${list}`);
    await page.locator(row).first().click();
    await expect(page).toHaveURL(new RegExp(`/${list}/[0-9a-f-]{36}$`));
    await expectSoundPage(page);
  }
  // The page shown last is the one of a car: every part of its record
  const car = page.url();
  for (const tab of ['care', 'body', 'papers', 'rentals']) {
    await page.goto(`${car}?tab=${tab}`);
    await expectSoundPage(page);
  }
  expect(found).toEqual([]);
});

test('the contract is prepared on a sound page, then read by whoever holds its link', async ({
  page,
}) => {
  const found = complaints(page);
  await signIn(page, people.admin);
  // Not "today": in the evening no departure is left.
  const answer = await page.request.get('/api/office/jasmin/reservations?status=Confirmed');
  const next = (await answer.json()).items[0];
  await page.goto(`/office/jasmin/reservations/${next.id}/contract`);
  await expectSoundPage(page);

  await page.getByRole('button', { name: 'Send to the customer' }).click();
  const panel = page.getByRole('dialog');
  await panel.getByRole('button', { name: 'Send to the customer' }).click();
  const link = (await panel.locator('.address').textContent())!.trim();
  await page.goto(link);
  await expect(page.getByRole('heading', { name: 'Your contract' })).toBeVisible();
  await expectSoundPage(page);
  expect(found).toEqual([]);
});
