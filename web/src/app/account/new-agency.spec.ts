import { slugOf } from './new-agency';

describe('The address proposed for an agency', () => {
  it('comes from its name, without accents or spaces', () => {
    expect(slugOf('Étoile du Sud')).toBe('etoile-du-sud');
    expect(slugOf('  Auto & Co, Sfax ')).toBe('auto-co-sfax');
  });

  it('never ends with a hyphen, even when it is cut', () => {
    expect(slugOf(`${'a'.repeat(39)} bcd`)).toBe('a'.repeat(39));
  });
});
