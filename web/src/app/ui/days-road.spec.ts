import { addDays, daysBetween } from '../core/zoned';
import { roadLength, roadStart } from './days-road';

const today = '2026-12-27';

describe('the road of the days', () => {
  it('grows by whole weeks, and always keeps room after the return', () => {
    for (const lastDay of [3, 17, 18, 21, 45, 60, 90, 94]) {
      expect(roadLength(lastDay) % 7).toBe(0);
      expect(roadLength(lastDay) - lastDay).toBeGreaterThanOrEqual(4);
    }
  });

  it('stays still for a short rental close to its first day', () => {
    expect(roadStart(today, today, addDays(today, 14), addDays(today, 17))).toBe(today);
  });

  it('shows both milestones, whatever the departure and the length', () => {
    for (let departure = 0; departure <= 330; departure += 3)
      for (const days of [0, 1, 20, 21, 45, 90]) {
        const from = addDays(today, departure);
        const to = addDays(from, days);
        const start = roadStart(today, today, from, to);
        expect(daysBetween(start, from)).toBeGreaterThanOrEqual(0);
        expect(daysBetween(start, to)).toBeLessThan(roadLength(daysBetween(start, to)));
      }
  });

  it('never starts before today', () => {
    expect(roadStart(today, addDays(today, 40), addDays(today, 1), addDays(today, 3))).toBe(today);
  });
});
