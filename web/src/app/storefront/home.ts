import { httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, linkedSignal } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { Router, RouterLink } from '@angular/router';
import { kept } from '../core/api';
import type { AgencyCard } from '../core/api.types';
import { Format } from '../core/format';
import { I18n } from '../core/i18n';
import { publicPage } from '../core/page-title';
import { Session } from '../core/session';
import { addDays, daysBetween, hourToNumber, localDay, localHour } from '../core/zoned';
import { LanguageSwitch } from '../ui/language-switch';
import { Logo } from '../ui/logo';
import { RoadScene } from '../ui/road-scene';
import { Agencies } from './home/agencies';
import { Care } from './home/care';
import { Journey } from './home/journey';
import { ForAgencies } from './home/for-agencies';
import { Questions, QUESTIONS } from './home/questions';

/** The front door: choose an agency and dates at once, then read what the service does for each side of the counter. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    Agencies,
    Care,
    ForAgencies,
    Journey,
    LanguageSwitch,
    Logo,
    MatButton,
    Questions,
    RoadScene,
    RouterLink,
  ],
  templateUrl: './home.html',
  styleUrl: './home.scss',
})
export default class Home {
  private readonly i18n = inject(I18n);
  private readonly router = inject(Router);
  protected readonly t = this.i18n.t;
  protected readonly session = inject(Session);
  protected readonly agencies = httpResource<AgencyCard[]>(() => '/api/agencies');
  protected readonly list = kept(this.agencies);
  private readonly zone = inject(Format).zone();
  protected readonly now = hourToNumber(localHour(new Date(), this.zone));
  protected readonly today = localDay(new Date(), this.zone);

  /** Milestones while they fit in three columns, then a list by city. */
  protected readonly many = computed(() => (this.list()?.length ?? 0) > 6);
  protected readonly byCity = computed(() =>
    [...(this.list() ?? [])].sort(
      (a, b) => a.city.localeCompare(b.city, 'fr') || a.name.localeCompare(b.name, 'fr'),
    ),
  );
  protected readonly demo = computed(() => this.list()?.some((agency) => agency.demo) ?? false);
  protected readonly slug = linkedSignal(() => this.list()?.[0]?.slug ?? '');
  protected readonly from = linkedSignal(() => addDays(this.today, 1));
  protected readonly to = linkedSignal<string, string>({
    source: this.from,
    computation: (from, previous) =>
      previous && previous.value > from ? previous.value : addDays(from, 3),
  });
  protected readonly days = computed(() => daysBetween(this.from(), this.to()));
  protected readonly length = computed(() =>
    this.i18n.count(this.days(), ['jour', 'jours'], ['day', 'days']),
  );
  protected readonly cities = computed(() => {
    const every = [...new Set(this.list()?.map((agency) => agency.city))];
    const cities = every.slice(0, 5);
    const last = cities.pop() ?? '';
    return cities.length ? `${cities.join(', ')} ${this.t('et', 'and')} ${last}` : last;
  });

  constructor() {
    publicPage(() => ({
      title: this.t(
        'Location de voitures en Tunisie, prix complet et contrat en ligne | Fleetly',
        'Car rental in Tunisia, full price and online contract | Fleetly',
      ),
      description: this.t(
        `Louez une voiture${this.cities() ? ` à ${this.cities()}` : ' en Tunisie'} : voitures vraiment libres, prix taxes comprises, contrat à lire avant de venir. Pour les agences : calendrier, entretien, contrats et factures.`,
        `Rent a car${this.cities() ? ` in ${this.cities()}` : ' in Tunisia'}: cars that are really free, prices with taxes, a contract to read before you come. For agencies: calendar, maintenance, contracts and invoices.`,
      ),
      data: {
        '@graph': [
          {
            '@type': 'WebSite',
            name: 'Fleetly',
            url: location.origin,
            inLanguage: this.i18n.lang(),
          },
          {
            '@type': 'FAQPage',
            mainEntity: QUESTIONS.map(([question, answer]) => ({
              '@type': 'Question',
              name: this.t(...question),
              acceptedAnswer: { '@type': 'Answer', text: this.t(...answer) },
            })),
          },
        ],
      },
    }));
  }

  protected go(event: Event): void {
    event.preventDefault();
    void this.router.navigate(['/a', this.slug()], {
      queryParams: { from: `${this.from()}T09:00`, to: `${this.to()}T09:00` },
    });
  }
}
