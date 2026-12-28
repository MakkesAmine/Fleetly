import { TestBed } from '@angular/core/testing';
import { Format } from './format';
import { I18n } from './i18n';

describe('the two languages', () => {
  const start = (lang: string) => {
    localStorage.setItem('fleetly.lang', lang);
    return { i18n: TestBed.inject(I18n), format: TestBed.inject(Format) };
  };

  it('counts as each language does: zero is singular in French, plural in English', () => {
    const { i18n } = start('fr');
    const cars = (n: number) => i18n.count(n, ['voiture', 'voitures'], ['car', 'cars']);
    expect([0, 1, 2].map(cars)).toEqual(['0 voiture', '1 voiture', '2 voitures']);

    i18n.lang.set('en');
    expect([0, 1, 2].map(cars)).toEqual(['0 cars', '1 car', '2 cars']);
  });

  it('writes amounts with their three decimals, from whole millimes', () => {
    const { i18n, format } = start('fr');
    expect(format.money(1_234_500).replace(/\s/g, ' ')).toBe('1 234,500 DT');

    i18n.lang.set('en');
    expect(format.money(1_234_500).replace(/\s/g, ' ')).toBe('1,234.500 TND');
  });

  it('shows the hour of the agency, whatever the clock of the reader', () => {
    const { format } = start('en');
    expect(format.time('2027-01-14T23:30:00Z')).toBe('00:30');
    format.zone.set('Asia/Tokyo');
    expect(format.time('2027-01-14T23:30:00Z')).toBe('08:30');
    expect(format.shortDay('2027-01-14')).toBe('14/01/2027');
  });
});
