/** Opens WhatsApp with the message already written. Eight digits are a Tunisian number, without its country code. */
export function chatLink(phone: string, text: string): string {
  const digits = phone.replace(/\D/g, '').replace(/^00/, '');
  return `https://wa.me/${digits.length === 8 ? '216' + digits : digits}?text=${encodeURIComponent(text)}`;
}
