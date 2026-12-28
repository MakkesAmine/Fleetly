import { httpResource } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  linkedSignal,
  signal,
  untracked,
} from '@angular/core';
import { MatButton } from '@angular/material/button';
import { Router, RouterLink } from '@angular/router';
import { kept } from '../core/api';
import type { SearchResult, VehicleOffer } from '../core/api.types';
import { explain } from '../core/errors';
import { Format } from '../core/format';
import { I18n } from '../core/i18n';
import { Labels } from '../core/labels';
import { publicPage } from '../core/page-title';
import {
  addDays,
  daysBetween,
  hourToNumber,
  localDay,
  localHour,
  numberToHour,
  toInstant,
} from '../core/zoned';
import { CarPhoto } from '../ui/car-photo';
import { DaysRoad, roadLength, roadStart } from '../ui/days-road';
import { Icon } from '../ui/icon';
import { PriceTable } from '../ui/price-table';
import { RoadScene } from '../ui/road-scene';
import { stretchForDays } from '../ui/stretch';
import { Agency } from './agency';
import { AgencyHeader } from './agency-header';

/** The storefront: choose the days on the road, the hours in the sky, and read every price at once. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [AgencyHeader, CarPhoto, DaysRoad, Icon, MatButton, PriceTable, RoadScene, RouterLink],
  templateUrl: './offers.html',
  styleUrl: './offers.scss',
})
export default class Offers {
  private readonly i18n = inject(I18n);
  private readonly router = inject(Router);
  protected readonly t = this.i18n.t;
  protected readonly format = inject(Format);
  protected readonly labels = inject(Labels);
  protected readonly agency = inject(Agency);
  protected readonly stretch = stretchForDays;

  // The dates live in the address: a link can be sent, and "back" finds them again.
  readonly from = input<string>();
  readonly to = input<string>();

  protected readonly zone = computed(() => this.agency.profile()?.timeZone ?? 'Africa/Tunis');
  protected readonly today = computed(
    () => this.agency.profile()?.today ?? localDay(new Date(), this.zone()),
  );
  protected readonly opens = computed(() =>
    hourToNumber(this.agency.profile()?.opensAt ?? '08:00'),
  );
  protected readonly closes = computed(() =>
    hourToNumber(this.agency.profile()?.closesAt ?? '19:00'),
  );

  protected readonly fromDay = linkedSignal(() => valid(this.from()) ?? addDays(this.today(), 1));
  protected readonly toDay = linkedSignal(() => valid(this.to()) ?? addDays(this.fromDay(), 3));
  protected readonly fromHour = linkedSignal(
    () => hourOf(this.from()) ?? Math.max(9, this.opens()),
  );
  protected readonly toHour = linkedSignal(() => hourOf(this.to()) ?? Math.max(9, this.opens()));
  protected readonly start = linkedSignal(() =>
    roadStart(this.today(), this.today(), untracked(this.fromDay), untracked(this.toDay)),
  );
  protected readonly most = computed(() => this.agency.profile()?.maxRentalDays ?? 90);
  protected readonly lengths = [3, 7, 14, 30, 60, 90];
  /** The hour touched last colours the sky. */
  protected readonly skyHour = linkedSignal(() => this.fromHour());

  protected readonly wanted = computed(() => ({
    from: toInstant(this.fromDay(), numberToHour(this.fromHour()), this.zone()),
    to: toInstant(this.toDay(), numberToHour(this.toHour()), this.zone()),
    window: this.start(),
  }));
  /** Only the hours can do this, on a single day. The server has nothing to say about it. */
  private readonly reversed = computed(() => this.wanted().to <= this.wanted().from);
  private readonly asked = signal<{ from: string; to: string; window: string } | null>(null);
  protected readonly search = httpResource<SearchResult>(() => {
    const [asked, slug] = [this.asked(), this.agency.profile()?.slug];
    return asked && slug ? { url: `/api/agencies/${slug}/offers`, params: asked } : undefined;
  });
  private readonly result = kept(this.search);

  protected readonly className = signal<string | null>(null);
  protected readonly automatic = signal(false);
  protected readonly open = signal<string | null>(null);

  protected readonly classes = computed(() => [
    ...new Set(this.result()?.offers.map((offer) => offer.className)),
  ]);
  /** The free cars first: the others say when they come back. */
  protected readonly offers = computed(() =>
    this.result()
      ?.offers.filter(
        (offer) =>
          (!this.className() || offer.className === this.className()) &&
          (!this.automatic() || offer.gearbox === 'Automatic'),
      )
      .sort((a, b) => Number(b.free) - Number(a.free)),
  );
  protected readonly free = computed(
    () => this.offers()?.filter((offer) => offer.free).length ?? 0,
  );
  protected readonly days = computed(() => {
    // What the server will bill; before its answer, the days of the calendar.
    const billed = this.result()?.offers[0]?.price.days;
    return this.result()?.from === this.wanted().from && billed
      ? billed
      : Math.max(1, daysBetween(this.fromDay(), this.toDay()));
  });
  protected readonly failure = computed(() =>
    this.reversed()
      ? this.t('Le retour doit suivre le départ.', 'The return must come after the pick-up.')
      : this.search.error()
        ? explain(this.search.error(), this.i18n)
        : '',
  );
  protected readonly position = computed(() => {
    const middle =
      (daysBetween(this.start(), this.fromDay()) + daysBetween(this.start(), this.toDay()) + 1) / 2;
    const shown = roadLength(daysBetween(this.start(), this.toDay()));
    return Math.max(16, Math.min(84, (middle / shown) * 100));
  });
  /** The first free car lends its colour to the scene. */
  protected readonly star = computed(
    () =>
      this.offers()?.find((offer) => offer.id === this.open()) ??
      this.offers()?.find((offer) => offer.free),
  );
  protected readonly query = computed(() => ({
    from: `${this.fromDay()}T${numberToHour(this.fromHour())}`,
    to: `${this.toDay()}T${numberToHour(this.toHour())}`,
  }));

  constructor() {
    publicPage(() => {
      const agency = this.agency.profile();
      if (!agency) return undefined;
      const names = [...new Set(this.result()?.offers.map((offer) => offer.name))].slice(0, 6);
      return {
        title: `${this.t('Location de voitures à', 'Car rental in')} ${agency.city}, ${agency.name} | Fleetly`,
        description: `${this.t(`Louez une voiture à ${agency.city} chez ${agency.name}, de quelques heures à ${agency.maxRentalDays} jours, au prix complet.`, `Rent a car in ${agency.city} from ${agency.name}, from a few hours to ${agency.maxRentalDays} days, at the full price.`)} ${names.join(', ')}`,
        image: `/cars/${this.result()?.offers.find((offer) => offer.photoKey)?.photoKey ?? 'renault-clio'}.webp`,
        data: {
          '@type': 'AutoRental',
          name: agency.name,
          legalName: agency.legalName,
          url: `${location.origin}/a/${agency.slug}`,
          telephone: agency.phone,
          email: agency.email,
          address: {
            '@type': 'PostalAddress',
            streetAddress: agency.address,
            addressLocality: agency.city,
            addressCountry: 'TN',
          },
          openingHours: `Mo-Su ${agency.opensAt.slice(0, 5)}-${agency.closesAt.slice(0, 5)}`,
          currenciesAccepted: 'TND',
        },
      };
    });
    // While a milestone is dragged, one question is asked when the hand slows down, not one per pixel.
    effect((onCleanup) => {
      const wanted = this.wanted();
      if (!this.agency.profile() || this.reversed()) return;
      const timer = setTimeout(() => this.asked.set(wanted), untracked(this.asked) ? 120 : 0);
      onCleanup(() => clearTimeout(timer));
    });
  }

  protected hours = (value: number) => numberToHour(value);
  protected i18nDays = () => this.i18n.count(this.days(), ['jour', 'jours'], ['day', 'days']);
  protected i18nFree = () =>
    this.free()
      ? this.i18n.count(
          this.free(),
          ['voiture libre à ces heures', 'voitures libres à ces heures'],
          ['car free at these times', 'cars free at these times'],
        )
      : this.t('Aucune voiture libre à ces heures', 'No car free at these times');

  protected setHour(which: 'from' | 'to', value: string): void {
    const hour = Number(value);
    (which === 'from' ? this.fromHour : this.toHour).set(hour);
    this.skyHour.set(hour);
  }

  /** From the date fields and the ready-made lengths: exact, however far. */
  protected plan(from: string, to: string): void {
    if (!from || !to) return;
    const last = addDays(from, this.most());
    // A pick-up chosen after the return moves the return with it: the rental keeps its length
    const late = to < from || (to === from && this.toHour() <= this.fromHour());
    const back =
      late && from !== this.fromDay()
        ? addDays(from, daysBetween(this.fromDay(), this.toDay()))
        : to < from
          ? from
          : to;
    this.fromDay.set(from);
    this.toDay.set(back > last ? last : back);
    // Back on the same day: a few hours later
    if (back === from && this.toHour() <= this.fromHour()) {
      this.toHour.set(Math.min(this.closes(), this.fromHour() + 4));
    }
    this.start.set(roadStart(this.today(), this.start(), from, this.toDay()));
    this.remember();
  }

  protected dayAfter = (days: number) => addDays(this.fromDay(), days);
  protected i18nLength = (days: number) =>
    days < 7
      ? this.i18n.count(days, ['jour', 'jours'], ['day', 'days'])
      : days < 30
        ? this.i18n.count(days / 7, ['semaine', 'semaines'], ['week', 'weeks'])
        : this.i18n.count(days / 30, ['mois', 'mois'], ['month', 'months']);

  protected remember(): void {
    void this.router.navigate([], { queryParams: this.query(), replaceUrl: true });
  }

  protected toggle(offer: VehicleOffer): void {
    this.open.update((open) => (open === offer.id ? null : offer.id));
    this.remember();
  }

  /** Same length, first moment when this car is free. */
  protected shift(offer: VehicleOffer): void {
    const length = daysBetween(this.fromDay(), this.toDay());
    const day = localDay(offer.freeFrom!, this.zone());
    const hour = hourToNumber(localHour(offer.freeFrom!, this.zone()));
    this.fromDay.set(day);
    this.toDay.set(addDays(day, length));
    this.fromHour.set(hour);
    this.toHour.set(hour);
    this.start.set(roadStart(this.today(), this.start(), day, this.toDay()));
    this.open.set(offer.id);
    this.remember();
  }

  /** Where a moment falls in the days shown, in percent. */
  protected at(moment: string): number {
    const [first, last] = [
      Date.parse(this.result()!.windowFrom),
      Date.parse(this.result()!.windowTo),
    ];
    return Math.max(0, Math.min(100, ((Date.parse(moment) - first) / (last - first)) * 100));
  }
}

const valid = (moment?: string) =>
  /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}$/.test(moment ?? '') ? moment!.slice(0, 10) : undefined;
const hourOf = (moment?: string) => (valid(moment) ? hourToNumber(moment!.slice(11)) : undefined);
