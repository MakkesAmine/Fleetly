import AxeBuilder from '@axe-core/playwright';
import { expect, test } from '@playwright/test';

test.beforeEach(async ({ page }) => {
  const errors: string[] = [];
  page.on('console', (message) => message.type() === 'error' && errors.push(message.text()));
  page.on('pageerror', (error) => errors.push(error.message));
  await page.emulateMedia({ reducedMotion: 'reduce' });
  await page.goto('/style');
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Fleetly');
  await page.evaluate(() => document.fonts.ready);
  expect(errors).toEqual([]);
});

test('has no accessibility violation', async ({ page }) => {
  const { violations } = await new AxeBuilder({ page }).analyze();

  expect(violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target).join(', ')}`)).toEqual([]);
});

test('never scrolls sideways', async ({ page }) => {
  const overflow = await page.evaluate(
    () => document.documentElement.scrollWidth - document.documentElement.clientWidth,
  );

  expect(overflow).toBe(0);
});

test('draws the two typefaces from its own files', async ({ page }) => {
  const loaded = await page.evaluate(() =>
    [...document.fonts].filter((font) => font.status === 'loaded').map((font) => font.family),
  );

  expect(loaded.join()).toContain('Anybody Variable');
  expect(loaded.join()).toContain('Instrument Sans Variable');
});

test('widens the word when the rental gets longer, with the keyboard only', async ({ page }) => {
  const word = page.locator('output');
  const stretch = () => word.evaluate((element) => getComputedStyle(element).fontStretch);
  await expect(word).toHaveText('3 jours');
  expect(await stretch()).toBe('77%');

  await page.getByRole('slider', { name: 'Durée' }).focus();
  for (let i = 0; i < 4; i++) await page.keyboard.press('ArrowRight');

  await expect(word).toHaveText('7 jours');
  await expect.poll(stretch).toBe('105%');
});

test('shows where the keyboard is on every control', async ({ page }) => {
  const seen: string[] = [];
  for (let i = 0; i < 7; i++) {
    await page.keyboard.press('Tab');
    seen.push(
      await page.evaluate(() => {
        const focused = document.activeElement as HTMLElement;
        const name = focused.textContent?.trim() || focused.id.replace(/^mat-|-?\d+.*$/g, '');
        const field = focused.closest('.mat-mdc-form-field');
        if (field) return `${name}: ${field.classList.contains('mat-focused')}`;

        // Material hides the real checkbox: what counts is the ring people can see
        const ring = getComputedStyle(focused.closest('.mat-mdc-checkbox') ?? focused);
        const visible = ring.outlineStyle === 'solid' && parseFloat(ring.outlineWidth) >= 3;
        return `${name}: ${visible && ring.opacity !== '0'}`;
      }),
    );
  }

  expect(seen).toEqual([
    "Rejouer l'animation: true",
    'days: true',
    'Demander cette voiture: true',
    'Remettre à zéro: true',
    'Déclarer une panne: true',
    'input: true',
    'mdc-checkbox: true',
  ]);
});
