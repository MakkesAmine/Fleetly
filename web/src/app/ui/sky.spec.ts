import { skyAt } from './sky';

describe('skyAt', () => {
  it('is bright at noon and dark at night, with a readable ink', () => {
    expect(skyAt(12)).toMatchObject({ top: '#35b4f2', night: 0, ink: '#0b3b46' });
    expect(skyAt(22)).toMatchObject({ night: 1, ink: '#ffffff' });
  });

  it('never shows the sun and the moon at noon or at midnight together', () => {
    expect([skyAt(12).sun.visible, skyAt(12).moon.visible]).toEqual([true, false]);
    expect([skyAt(0).sun.visible, skyAt(0).moon.visible]).toEqual([false, true]);
  });

  it('gives a colour for every half hour', () => {
    for (let hour = 0; hour <= 24; hour += 0.5)
      expect(skyAt(hour).horizon).toMatch(/^#[0-9a-f]{6}$/);
  });
});
