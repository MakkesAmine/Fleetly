import { addDays, daysBetween, localDay, localHour, numberToHour, toInstant } from './zoned';

describe('zoned', () => {
  it('turns the hour of the agency into the right instant', () => {
    expect(toInstant('2027-01-14', '09:00', 'Africa/Tunis')).toBe('2027-01-14T08:00:00.000Z');
    expect(toInstant('2027-01-14', '00:30', 'Africa/Tunis')).toBe('2027-01-13T23:30:00.000Z');
  });

  it('follows the change of hour of the countries that have one', () => {
    expect(toInstant('2027-03-27', '09:00', 'Europe/Paris')).toBe('2027-03-27T08:00:00.000Z');
    expect(toInstant('2027-03-28', '09:00', 'Europe/Paris')).toBe('2027-03-28T07:00:00.000Z');
  });

  it('reads an instant with the clocks of the agency', () => {
    expect(localDay('2027-01-14T23:30:00Z', 'Africa/Tunis')).toBe('2027-01-15');
    expect(localHour('2027-01-14T23:30:00Z', 'Africa/Tunis')).toBe('00:30');
  });

  it('counts days across months and years', () => {
    expect(addDays('2026-12-30', 3)).toBe('2027-01-02');
    expect(daysBetween('2026-12-30', '2027-01-02')).toBe(3);
    expect(numberToHour(9.5)).toBe('09:30');
  });
});
