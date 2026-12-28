import { effect, Injectable, signal } from '@angular/core';

export type Lang = 'fr' | 'en';

const KEY = 'fleetly.lang';

/**
 * Every text is written once, in its two languages, where it is shown: t('Départ', 'Departure').
 * The compiler refuses a text without its translation, and changing the language redraws the page.
 */
@Injectable({ providedIn: 'root' })
export class I18n {
  readonly lang = signal<Lang>(firstLanguage());

  constructor() {
    effect(() => {
      document.documentElement.lang = this.lang();
      localStorage.setItem(KEY, this.lang());
    });
  }

  readonly t = (fr: string, en: string): string => (this.lang() === 'fr' ? spaced(fr) : en);

  /** 0 voiture, 1 voiture, 2 voitures; 0 cars, 1 car, 2 cars. */
  readonly count = (n: number, fr: [string, string], en: [string, string]): string =>
    this.lang() === 'fr' ? `${n} ${fr[n < 2 ? 0 : 1]}` : `${n} ${en[n === 1 ? 0 : 1]}`;
}

const done = new Map<string, string>();

/** French writes a space before : ; ? ! » and %, and that space never starts a line. */
function spaced(text: string): string {
  let clean = done.get(text);
  if (clean === undefined) {
    clean = text.replace(/ (?=[:;?!»%])/g, '\u00a0').replace(/« /g, '«\u00a0');
    done.set(text, clean);
  }
  return clean;
}

function firstLanguage(): Lang {
  // A search engine or a shared link can ask for one language: /a/jasmin?lang=en
  const asked = new URLSearchParams(location.search).get('lang');
  if (asked === 'fr' || asked === 'en') return asked;
  const saved = localStorage.getItem(KEY);
  if (saved === 'fr' || saved === 'en') return saved;
  return navigator.language.toLowerCase().startsWith('fr') ? 'fr' : 'en';
}
