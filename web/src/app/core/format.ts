import { inject, Injectable, signal } from '@angular/core';
import { I18n } from './i18n';
import { localDay } from './zoned';

/** Writes dates, amounts and distances in the language of the reader and the time zone of the agency. */
@Injectable({ providedIn: 'root' })
export class Format {
  private readonly i18n = inject(I18n);
  private readonly dates = new Map<string, Intl.DateTimeFormat>();
  private readonly numbers = new Map<string, Intl.NumberFormat>();

  readonly zone = signal('Africa/Tunis');

  /** Thu 14 Jan */
  readonly day = (at: string) =>
    this.date(at, { weekday: 'short', day: 'numeric', month: 'short' });
  /** Thursday 14 January */
  readonly longDay = (at: string) =>
    this.date(at, { weekday: 'long', day: 'numeric', month: 'long' });
  /** 14/01/2027 */
  readonly shortDay = (at: string) =>
    this.date(at, { day: '2-digit', month: '2-digit', year: 'numeric' });
  readonly weekday = (at: string) => this.date(at, { weekday: 'short' });
  readonly dayNumber = (at: string) => this.date(at, { day: 'numeric' });
  readonly time = (at: string) => this.date(at, { hour: '2-digit', minute: '2-digit' });
  /** January 2027, from 2027-01 */
  readonly month = (month: string) =>
    this.date(`${month.slice(0, 7)}-01`, { month: 'long', year: 'numeric' });
  readonly shortMonth = (month: string) => this.date(`${month.slice(0, 7)}-01`, { month: 'short' });
  /** Thu 14 Jan at 09:00 */
  readonly moment = (at: string) => `${this.day(at)} ${this.i18n.t('à', 'at')} ${this.time(at)}`;
  readonly today = () => localDay(new Date(), this.zone());

  /** Amounts travel in millimes, whole numbers: 100000 is 100,000 DT. */
  readonly money = (millimes: number) =>
    `${this.number(millimes / 1000, 3, 3)}\u00a0${this.i18n.t('DT', 'TND')}`;
  /** The same without its unit, for a table that names it once. */
  readonly sum = (millimes: number) => this.number(millimes / 1000, 3, 3);
  /** For large figures where the millimes add nothing. */
  readonly dinars = (millimes: number) =>
    `${this.number(Math.round(millimes / 1000))}\u00a0${this.i18n.t('DT', 'TND')}`;
  readonly km = (km: number) => `${this.number(km)}\u00a0km`;
  readonly percent = (rate: number) => `${this.number(rate * 100, 0, 0)}\u00a0%`;
  readonly fuel = (eighths: number) =>
    eighths === 0
      ? this.i18n.t('vide', 'empty')
      : eighths === 8
        ? this.i18n.t('plein', 'full')
        : ['', '1/8', '1/4', '3/8', '1/2', '5/8', '3/4', '7/8'][eighths];

  readonly number = (value: number, min = 0, max = min) => {
    const key = `${this.locale()}|${min}|${max}`;
    let format = this.numbers.get(key);
    if (!format) {
      format = new Intl.NumberFormat(this.locale(), {
        minimumFractionDigits: min,
        maximumFractionDigits: max,
      });
      this.numbers.set(key, format);
    }
    return format.format(value);
  };

  private date(at: string, options: Intl.DateTimeFormatOptions): string {
    // A day without an hour belongs to no zone: it is read as it is written.
    const zone = at.length === 10 ? 'UTC' : this.zone();
    const key = `${this.locale()}|${zone}|${JSON.stringify(options)}`;
    let format = this.dates.get(key);
    if (!format) {
      format = new Intl.DateTimeFormat(this.locale(), { ...options, timeZone: zone });
      this.dates.set(key, format);
    }
    return format.format(new Date(at));
  }

  private locale() {
    return this.i18n.lang() === 'fr' ? 'fr-FR' : 'en-GB';
  }
}
