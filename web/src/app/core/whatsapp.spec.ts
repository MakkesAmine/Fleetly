import { chatLink } from './whatsapp';

describe('chatLink', () => {
  it('adds the code of Tunisia to a local number only', () => {
    expect(chatLink('20 000 118', 'Bonjour')).toBe('https://wa.me/21620000118?text=Bonjour');
    expect(chatLink('+33 1 99 00 00 00', 'x')).toBe('https://wa.me/33199000000?text=x');
    expect(chatLink('00216 20 000 118', 'x')).toBe('https://wa.me/21620000118?text=x');
  });

  it('keeps the message whole', () => {
    expect(chatLink('20000118', 'À payer : 10,000 DT & merci')).toContain(
      'text=%C3%80%20payer%20%3A%2010%2C000%20DT%20%26%20merci',
    );
  });
});
