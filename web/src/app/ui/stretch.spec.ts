import { stretchForDays } from './stretch';

describe('stretchForDays', () => {
  it('widens the letters with the length of the rental', () => {
    expect(stretchForDays(1)).toBe('63%');
    expect(stretchForDays(3)).toBe('77%');
    expect(stretchForDays(7)).toBe('105%');
  });

  it('stays within what the typeface can draw', () => {
    expect(stretchForDays(30)).toBe('142%');
    expect(stretchForDays(0)).toBe('56%');
    expect(stretchForDays(-4)).toBe('56%');
  });
});
