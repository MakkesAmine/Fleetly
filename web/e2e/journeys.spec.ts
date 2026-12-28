import { expect, Locator, Page, test } from '@playwright/test';
import { confirmAddress, emailed } from './mailbox';
import { complaints, needsDemoData, password, people, signIn } from './people';

needsDemoData();
test.describe.configure({ mode: 'default' });

const driver = {
  'Full name, as on the licence': 'Test Driver',
  'Email address': 'driver@example.test',
  Phone: '+216 00 000 999',
  Address: '1 rue des Essais',
  City: 'Tunis',
  'Date of birth': '1990-05-04',
  'Licence number': 'T-000001',
  'Licence issued on': '2015-06-01',
};

async function fill(form: Page | Locator, values: Record<string, string>): Promise<void> {
  // The help of a field is part of its label
  for (const [label, value] of Object.entries(values))
    await form.getByLabel(new RegExp(`^\\s*${label}`)).fill(value);
}

/** A driver as the storefront asks for: the e-mail is the one of the account. */
const { 'Email address': _, ...onlineDriver } = driver;

test('a new customer asks for a car, pays half by transfer, then cancels', async ({
  page,
  browser,
}, info) => {
  test.slow();
  const found = complaints(page);
  const email = `e2e-${info.project.name}-${Date.now()}@example.test`;
  await page.goto('/a/corail');
  await page
    .getByRole('button', { name: /^See the price/ })
    .first()
    .click();
  await page.getByRole('link', { name: 'Book this car' }).first().click();

  await fill(page, { 'Full name': 'Test Driver', 'Email address': email });
  await page.getByLabel(/^Password/).fill(password);
  await page.getByRole('button', { name: 'Create my account' }).click();
  await confirmAddress(page, email);

  await fill(page, onlineDriver);
  await page.getByRole('radio', { name: /^Half/ }).check();
  await page.getByRole('radio', { name: /^By bank transfer/ }).check();
  await page.getByRole('checkbox', { name: /I accept/ }).check();
  await page.getByRole('button', { name: 'Request this car' }).click();
  await expect(
    page.getByRole('heading', { level: 1, name: 'The car is kept for you' }),
  ).toBeVisible();
  const code = (await page.locator('header .fl-quiet').textContent())!.trim().split(' ').at(-1)!;
  await emailed(email, new RegExp(code));
  await page.getByLabel(/^\s*Transfer made/).fill('TR 4521');
  await page.getByRole('button', { name: 'Tell the agency' }).click();
  await expect(page.getByText(/Transfer announced on .*TR 4521/)).toBeVisible();

  // The agency finds the transfer on its account and writes it down: the customer sees it without reloading much
  const desk = await browser.newContext({
    baseURL: info.project.use.baseURL,
    viewport: info.project.use.viewport,
  });
  await desk.addInitScript(() => localStorage.setItem('fleetly.lang', 'en'));
  const theirs = await desk.newPage();
  await signIn(theirs, people.stranger);
  await theirs.goto(`/office/corail/reservations/${page.url().split('/').at(-1)}`);
  await theirs.getByRole('button', { name: 'Record a payment' }).click();
  const paper = theirs.getByRole('dialog');
  await expect(paper.getByRole('button', { name: 'Bank transfer', pressed: true })).toBeVisible();
  // Half of the price is proposed, as the customer chose
  await paper.getByRole('button', { name: 'I received this amount' }).click();
  await expect(theirs.getByRole('link', { name: 'Hand over the keys' })).toBeVisible();

  await page.reload();
  await expect(page.getByRole('heading', { level: 1, name: /^Pick-up/ })).toBeVisible();
  await expect(page.getByRole('link', { name: /Invoice F-/ })).toBeVisible();
  await expect(page.getByText('Left to pay')).toBeVisible();

  await page.getByRole('button', { name: 'Cancel the reservation' }).click();
  await page
    .getByRole('alertdialog')
    .or(page.getByRole('dialog'))
    .getByRole('button', { name: 'Cancel the reservation' })
    .click();
  await expect(
    page.getByRole('heading', { level: 1, name: 'Reservation cancelled' }),
  ).toBeVisible();
  await expect(page.getByRole('link', { name: /Credit note/ })).toBeVisible();
  await expect(page.getByText('To give back to you')).toBeVisible();

  // Fleetly moves no money: the agency gives it back, then says so
  await theirs.reload();
  await theirs.getByRole('button', { name: 'Record the refund' }).click();
  await paper.getByRole('button', { name: 'I gave this amount back' }).click();
  await expect(theirs.getByText(/given back, recorded/)).toBeVisible();
  await desk.close();
  await page.reload();
  await expect(page.getByText(/^\s*Given back:/)).toBeVisible();
  await expect(page.getByText('To give back to you')).toHaveCount(0);
  expect(found).toEqual([]);
});

test('someone opens an agency alone, and rents their first car the same day', async ({
  page,
}, info) => {
  test.slow();
  const found = complaints(page);
  const unique = `${info.project.name}-${String(Date.now()).slice(-7)}`;
  const email = `e2e-owner-${unique}@example.test`;
  await page.goto('/');
  await page.getByRole('link', { name: 'Open my agency' }).first().click();
  await fill(page, { 'Full name': 'New Owner', 'Email address': email });
  await page.getByLabel(/^Password/).fill(password);
  await page.getByRole('button', { name: 'Create my account' }).click();
  await confirmAddress(page, email);

  await fill(page, { 'Name of the agency': `Trial ${unique}` });
  await expect(page.getByLabel(/^\s*Address of your storefront/)).toHaveValue(`trial-${unique}`);
  await fill(page, {
    'Legal name': 'Trial SARL',
    'Tax number': '0000000/T/A/M/000',
    'Address\\s*$': '1 rue des Essais',
    City: 'Sfax',
    'Phone of the agency': '00 000 000',
  });
  await page.getByRole('button', { name: 'Open the agency' }).click();
  await expect(page).toHaveURL(`/office/trial-${unique}/today`);
  await expect(page.getByRole('heading', { name: 'Three steps to open' })).toBeVisible();

  // The bank account: a wrong number is refused by its key
  await page.goto(`/office/trial-${unique}/settings`);
  await fill(page, { 'Account number': '99 000 0000000000001 14', Bank: 'Test bank' });
  await fill(page, { Holder: 'Trial SARL' });
  await page.getByRole('button', { name: 'Save the account' }).click();
  await expect(page.getByRole('alert')).toBeVisible();
  await fill(page, { 'Account number': '99 000 0000000000001 13' });
  await page.getByRole('button', { name: 'Save the account' }).click();
  await expect(page.getByText(/IBAN TN59/)).toBeVisible();

  await addCar(page, 'First car', '901 TU 2001', `trial-${unique}`);
  await page.goto(`/a/trial-${unique}`);
  await expect(page.getByRole('button', { name: /^See the price/ })).toHaveCount(1);
  // One refused bank account, on purpose
  expect(found.filter((line) => !/ 4(00|22)|\/bank$/.test(line))).toEqual([]);
});

test('a forgotten password is changed by the link of an e-mail', async ({ page }, info) => {
  const email = `e2e-forgot-${info.project.name}-${Date.now()}@example.test`;
  await page.goto('/register');
  await fill(page, { 'Full name': 'Forgetful Person', 'Email address': email });
  await page.getByLabel(/^Password/).fill(`${password}-before`);
  await page.getByRole('button', { name: 'Create my account' }).click();
  await confirmAddress(page, email);
  await page.context().clearCookies();

  await page.goto('/sign-in');
  await page.getByRole('link', { name: 'Forgot your password?' }).click();
  await expect(page.getByRole('heading', { name: 'Forgotten password' })).toBeVisible();
  await page.getByLabel('Email address').fill(email);
  await page.getByRole('button', { name: 'Get the link' }).click();
  await expect(page.getByRole('status')).toContainText('valid for one hour');

  const link = new URL(await emailed(email, /https?:\/\/\S+\/reset\/[\w.-]+/));
  await page.goto(link.pathname);
  await page.getByLabel(/^\s*New password/).fill(password);
  await page.getByRole('button', { name: 'Change the password' }).click();
  await expect(page.getByRole('status')).toContainText('Done');
  await signIn(page, email);

  // The link works once
  await page.goto(link.pathname);
  await page.getByLabel(/^\s*New password/).fill(password);
  await page.getByRole('button', { name: 'Change the password' }).click();
  await expect(page.getByRole('alert')).toBeVisible();
});

test('two new cars live a whole rental: papers, contract, amendments, damage, repair', async ({
  page,
  browser,
}, info) => {
  test.slow();
  const found = complaints(page);
  const unique = `${info.project.name === 'mobile' ? 8 : 9}${String(Date.now()).slice(-3)}`;
  const [first, second] = [`Test ${unique} A`, `Test ${unique} B`];
  await signIn(page, people.stranger);
  // Open day and night, so that a customer can leave whatever the hour of this test.
  const hours = await openingHours(page, '00:00', '23:59');
  await addCar(page, first, `${unique} TU 1001`);
  await addCar(page, second, `${unique} TU 1002`);

  // At the desk
  await page.goto('/office/corail/reservations/new');
  await page.getByRole('radio', { name: new RegExp(first) }).click();
  const customer = `Driver ${unique}`;
  await fill(page, { ...driver, 'Full name, as on the licence': customer });
  // Half now, the rest with the keys
  await page.getByRole('checkbox', { name: /^I received/ }).check();
  const price = Number(await page.getByLabel('Amount').inputValue());
  await page.getByLabel('Amount').fill(String(Math.ceil(price / 2)));
  await page.getByRole('button', { name: 'Card' }).click();
  await page.getByRole('button', { name: 'Book', exact: true }).click();
  await expect(page.getByRole('heading', { level: 1, name: customer })).toBeVisible();
  const reservation = page.url();
  await expect(page.getByRole('link', { name: /Invoice F-/ })).toBeVisible();
  await page.getByRole('button', { name: 'Add a driver' }).click();
  await fill(page.getByRole('dialog'), {
    'Full name': 'Second Driver',
    'Date of birth': '1991-02-03',
    'Licence number': 'T-000002',
    'Licence issued on': '2016-01-01',
  });
  await page.getByRole('dialog').getByRole('button', { name: 'Add', exact: true }).click();
  await expect(page.getByText('Driver added.')).toBeVisible();

  // The contract: filled in, saved, sent as a link, read by the customer
  await page.getByRole('link', { name: 'Fill in the contract' }).click();
  await expect(page.getByRole('heading', { level: 1, name: 'Prepare the contract' })).toBeVisible();
  const save = page.getByRole('button', { name: /^Saved?$/ });
  await expect(save).toBeDisabled();
  await page.getByLabel('Document number').first().fill('123');
  await page.getByLabel('Document number').nth(1).fill('X1234567');
  await page.getByLabel('Identity document').nth(1).selectOption('Passport');
  await save.click();
  await expect(page.getByRole('alert')).toContainText('8 digits');
  await page.getByLabel('Document number').first().fill('01234567');
  await page
    .getByLabel('Special terms')
    .or(page.getByLabel(/^\s*Only what adds/))
    .fill('Test car');
  await save.click();
  await expect(page.getByText('Contract saved.')).toBeVisible();
  await page.getByRole('button', { name: 'Send to the customer' }).click();
  const sending = page.getByRole('dialog');
  await sending.getByRole('button', { name: 'Send to the customer' }).click();
  const link = (await sending.locator('.address').textContent())!.trim();
  await sending.getByRole('button', { name: 'Done' }).click();
  await emailed(driver['Email address'], new RegExp(link.split('/').at(-1)!));
  const pdf = await page.request.get(
    (await page.getByRole('link', { name: 'Open the PDF' }).getAttribute('href'))!,
  );
  expect((await pdf.body()).subarray(0, 5).toString()).toBe('%PDF-');
  const visitor = await browser.newContext({ viewport: info.project.use.viewport });
  await visitor.addInitScript(() => localStorage.setItem('fleetly.lang', 'en'));
  const theirs = await visitor.newPage();
  await theirs.goto(link);
  await expect(theirs.getByRole('heading', { level: 1, name: 'Your contract' })).toBeVisible();
  await expect(theirs.getByText(customer)).toBeVisible();
  await visitor.close();

  // The other car, one row below: by hand with a mouse, by the list on a phone
  await page.goto('/office/corail/calendar');
  const stay = page.locator('.stay button', { hasText: customer });
  await stay.scrollIntoViewIfNeeded();
  if (info.project.name === 'mobile') {
    await stay.click();
    await page
      .getByLabel('Move to')
      .selectOption({ label: await optionWith(page.getByLabel('Move to'), second) });
    await page.getByRole('button', { name: 'Move, at the same price' }).click();
  } else {
    const box = (await stay.boundingBox())!;
    await page.mouse.move(box.x + 40, box.y + box.height / 2);
    await page.mouse.down();
    await page.mouse.move(box.x + 42, box.y + box.height / 2 + 30, { steps: 4 });
    await page.mouse.move(box.x + 42, box.y + box.height / 2 + 60, { steps: 4 });
    await page.mouse.up();
  }
  await expect(page.getByText(`${customer} leaves with ${second}`)).toBeVisible();

  // The keys
  await page.goto(reservation);
  await expect(page.locator('header').getByRole('link', { name: second })).toBeVisible();
  await page.getByRole('link', { name: 'Hand over the keys' }).click();
  const leave = page.getByRole('button', { name: 'Sign and hand over the keys' });
  await expect(leave).toBeDisabled();
  await page.getByRole('checkbox', { name: /^I received the deposit/ }).check();
  await sign(page);
  await expect(page.getByRole('img', { name: 'Signature of the customer' })).toBeVisible();
  // The rest of the price is still missing
  await expect(leave).toBeDisabled();
  await page.getByRole('checkbox', { name: /^I received \d/ }).check();
  await leave.click();
  await expect(page.getByText(/Contract C-\d{4}-\d{5} signed/)).toBeVisible();

  // On the road: longer, late, then another car
  const panel = page.getByRole('dialog');
  await page.getByRole('button', { name: 'Extend' }).click();
  await panel.getByLabel('New return').fill(await later(panel.getByLabel('New return'), 24));
  await expect(panel.getByText(/^\s*Extra/)).toBeVisible();
  await sign(panel);
  await panel.getByRole('button', { name: 'Sign the amendment' }).click();
  await expect(page.getByText('Rental extended, amendment signed.')).toBeVisible();

  await page.getByRole('button', { name: 'Late return' }).click();
  await panel
    .getByLabel('Expected return')
    .fill(await later(panel.getByLabel('Expected return'), 5));
  await panel.getByRole('button', { name: 'Record the delay' }).click();
  await expect(page.getByText(/Delay recorded/)).toBeVisible();

  await page.getByRole('button', { name: 'Give another car' }).click();
  await panel
    .getByLabel('New car')
    .selectOption({ label: await optionWith(panel.getByLabel('New car'), first) });
  await panel.getByLabel('What happened').fill('Engine light');
  await sign(panel);
  await panel.getByRole('button', { name: 'Hand over the new keys' }).click();
  await expect(page.locator('header').getByRole('link', { name: first })).toBeVisible();
  await expect(page.getByRole('link', { name: /Amendment/ })).toHaveCount(2);

  // Back, with a dent
  await page.getByRole('link', { name: 'Take the car back' }).click();
  await page.getByRole('button', { name: 'Dent' }).click();
  await page.getByLabel('Part of the car').selectOption('Hood');
  await page.getByRole('button', { name: 'Add to this part' }).click();
  await page.getByLabel(/To keep from the deposit/).fill('150');
  await page.getByRole('button', { name: 'Take the car back and close' }).click();
  await expect(page.getByText(/contract closed/)).toBeVisible();
  await expect(page.getByText(/150\.000.*kept: New damage at the return/)).toBeVisible();

  // The repair, then both cars leave the fleet
  await page.locator('header').getByRole('link', { name: first }).click();
  await page.getByRole('link', { name: /^Condition and damage/ }).click();
  await page.getByRole('button', { name: 'Open the case' }).click();
  await panel.getByLabel(/Cost of the repair/).fill('180');
  await panel.getByRole('button', { name: 'Close the case' }).click();
  await expect(page.getByText('Case closed, expense recorded.')).toBeVisible();
  for (const name of [first, second]) {
    await page.goto('/office/corail/fleet');
    await page.getByRole('link', { name: new RegExp(name) }).click();
    await page.getByRole('button', { name: 'Other actions' }).click();
    await page.getByRole('menuitem', { name: 'Sold' }).click();
    await page
      .getByRole('dialog')
      .or(page.getByRole('alertdialog'))
      .getByRole('button', { name: /Sold|sold|Yes/ })
      .click();
    await expect(page.getByText('Left the fleet').first()).toBeVisible();
  }
  await openingHours(page, ...hours);
  expect(found).toEqual([]);
});

test('a breakdown finds another car for the customers who were waiting', async ({ page }) => {
  test.skip(
    test.info().project.name === 'mobile',
    'The cars are blocked from the desktop calendar.',
  );
  const found = complaints(page);
  await signIn(page, people.employee);
  await page.goto('/office/jasmin/calendar');
  const cars = page.locator('.cars .car');
  await expect(cars.first()).toBeVisible();

  // The first car that is at the agency with someone waiting for it
  for (let index = 0; index < (await cars.count()); index++) {
    await cars
      .nth(index)
      .getByRole('button', { name: /^Block/ })
      .click();
    const panel = page.getByRole('dialog');
    await expect(
      panel
        .getByText(
          /customers? changes? car|loses? their booking|No reservation is affected|The car is with|Already off the road/,
        )
        .first(),
    ).toBeVisible();
    if (
      (await panel.getByText(/customers? changes? car/).count()) &&
      !(await panel.getByText(/The car is with|Already off the road/).count())
    )
      break;
    await page.keyboard.press('Escape');
    await expect(panel).toHaveCount(0);
  }
  const panel = page.getByRole('dialog');
  // Each run takes one car away: after many runs, the demo data must be filled again
  await expect(panel, 'no car left with a customer to move: reset the demo data').toBeVisible();
  const choices = panel.getByRole('combobox');
  // The first customer who gets a car, and its name as the list shows it
  const names = await choices.evaluateAll((fields) =>
    fields.map((field) => {
      const { value, text } = (field as HTMLSelectElement).selectedOptions[0];
      return value ? text.trim().split(',')[0] : '';
    }),
  );
  expect(names.some(Boolean)).toBe(true);
  const request = page.waitForRequest((sent) => sent.url().endsWith('/blocks'));
  await panel
    .getByRole('button', { name: /^Block(, move and cancel| and change the car)$/ })
    .click();
  const { resolutions } = (await request).postDataJSON();
  await expect(page.getByText(/is blocked\. .*customers? moved, same price/)).toBeVisible();
  await expect(panel).toHaveCount(0);

  const index = names.findIndex(Boolean);
  await page.goto(`/office/jasmin/reservations/${resolutions[index].reservationId}`);
  const [, car, plate] = names[index].match(/^(.*) \(\d+ TU (\d+)\)$/)!;
  const heading = page.locator('header', { has: page.getByRole('heading', { level: 1 }) });
  await expect(heading.getByRole('link', { name: car })).toBeVisible();
  await expect(heading.getByRole('img', { name: `Tunisia ${plate}` })).toBeVisible();
  expect(found).toEqual([]);
});

test('a rental of 45 days is chosen and priced', async ({ page }) => {
  const found = complaints(page);
  await page.goto('/a/ribat');
  await page.getByRole('button', { name: '1 month' }).click();
  const back = page.getByLabel('Return', { exact: true });
  const field = back.or(page.getByLabel('Return day')).first();
  await expect(field).toBeVisible();
  // Leaving on the day chosen for the return moves the return: the length stays
  const [leaving, returning] = [0, 1].map((n) => page.locator('input[type=date]').nth(n));
  await expect(page.getByText('30 days').first()).toBeVisible();
  const day = await returning.inputValue();
  await leaving.fill(day);
  await leaving.blur();
  await expect(returning).not.toHaveValue(day);
  await expect(page.getByText('30 days').first()).toBeVisible();

  // Back on the same day: a few hours later
  await returning.fill(day);
  await returning.blur();
  await expect(page.getByText('1 day', { exact: true }).first()).toBeVisible();

  // After the reservations of the demonstration, which end within two months: some cars are free
  for (const [index, days] of [70, 115].entries()) {
    const day = new Date(Date.now() + days * 86_400_000).toISOString().slice(0, 10);
    await page.locator('input[type=date]').nth(index).fill(day);
    await page.locator('input[type=date]').nth(index).blur();
  }
  await expect(page.getByText('45 days').first()).toBeVisible();

  // Both milestones stay on the road, whole
  const road = (await page.locator('fl-days-road').boundingBox())!;
  for (const stone of await page.getByRole('slider').all()) {
    const box = await stone.boundingBox();
    if (!box) continue;
    expect(box.x).toBeGreaterThanOrEqual(road.x - 1);
    expect(box.x + box.width).toBeLessThanOrEqual(road.x + road.width + 1);
  }
  await expect(page.getByRole('button', { name: /^See the price/ }).first()).toBeVisible();
  expect(found).toEqual([]);
});

test('an agency never sees the office of another one', async ({ page }) => {
  await signIn(page, people.stranger);
  await page.goto('/office/jasmin/today');
  await expect(page).toHaveURL('/nowhere');

  const answer = await page.request.get('/api/office/jasmin/reservations');
  expect(answer.status()).toBe(404);
});

async function addCar(page: Page, name: string, plate: string, agency = 'corail'): Promise<void> {
  const day = (days: number) => new Date(Date.now() + days * 86_400_000).toISOString().slice(0, 10);
  const panel = page.getByRole('dialog');
  await page.goto(`/office/${agency}/fleet`);
  await page.getByRole('button', { name: 'Add a car' }).first().click();
  await panel.getByLabel('Class').selectOption({ index: 1 });
  await fill(panel, {
    'Name shown to customers': name,
    Plate: plate,
    'First registration': day(-60),
  });
  await panel.getByRole('button', { name: 'Add to the fleet' }).click();
  await expect(page.getByRole('heading', { level: 1, name })).toBeVisible();
  await page.getByRole('link', { name: /^Papers/ }).click();
  for (const paper of ['Operating card', 'Technical inspection', 'Insurance', 'Road tax']) {
    await page
      .getByRole('listitem')
      .filter({ hasText: paper })
      .getByRole('button', { name: 'Renew' })
      .click();
    await fill(panel, { Number: `T-${plate}`, 'Issued on': day(-20), 'Valid until': day(300) });
    await panel.getByRole('button', { name: 'Save' }).click();
    await expect(panel).toHaveCount(0);
  }
  await expect(page.getByText('Missing')).toHaveCount(0);
}

/** The value of a date field, some hours later. */
async function later(field: Locator, hours: number): Promise<string> {
  return new Date(Date.parse(`${await field.inputValue()}Z`) + hours * 3_600_000)
    .toISOString()
    .slice(0, 16);
}

async function optionWith(list: Locator, text: string): Promise<string> {
  const option = list.locator('option', { hasText: text });
  await expect(option).toHaveCount(1);
  return (await option.textContent())!.trim();
}

async function openingHours(page: Page, opens: string, closes: string): Promise<[string, string]> {
  await page.goto('/office/corail/settings');
  const [from, to] = [page.getByLabel('Opens at'), page.getByLabel('Closes at')];
  await expect(from).toHaveValue(/:/);
  const before: [string, string] = [await from.inputValue(), await to.inputValue()];
  await from.fill(opens);
  await to.fill(closes);
  await page.getByRole('button', { name: 'Save the settings' }).click();
  await expect(page.getByText('Settings saved.')).toBeVisible();
  return before;
}

async function sign(page: Page | Locator): Promise<void> {
  const pad = page.getByRole('img', { name: 'Signature area' });
  await pad.scrollIntoViewIfNeeded();
  const box = (await pad.boundingBox())!;
  const { mouse } = pad.page();
  await mouse.move(box.x + 30, box.y + 90);
  await mouse.down();
  for (let i = 1; i <= 24; i++)
    await mouse.move(box.x + 30 + i * 8, box.y + 80 + Math.sin(i / 2) * 34);
  await mouse.up();
}
