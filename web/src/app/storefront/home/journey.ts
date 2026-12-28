import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import type { MarkDto } from '../../core/api.types';
import { I18n } from '../../core/i18n';
import { Car } from '../../ui/car';
import { CarPlan } from '../../ui/car-plan';
import { Icon } from '../../ui/icon';

type Words = [fr: string, en: string];
const STOPS: { name: Words; title: Words; text: Words }[] = [
  {
    name: ['Choisir', 'Choose'],
    title: ['Posez vos dates sur la route', 'Place your dates on the road'],
    text: [
      'De quelques heures à 90 jours. Chaque voiture dit si elle est libre, et sinon à partir de quand. Le prix affiché comprend la TVA, le prélèvement de l’État et le timbre.',
      'From a few hours to 90 days. Each car says whether it is free, and if not, from when. The price shown includes VAT, the State levy and the stamp duty.',
    ],
  },
  {
    name: ['Payer', 'Pay'],
    title: ['La voiture est gardée le temps de payer', 'The car is kept while you pay'],
    text: [
      'La moitié ou la totalité, par virement ou à l’agence : aucune carte n’est demandée ici. L’agence confirme dès qu’elle reçoit la somme, et vous recevez un e-mail.',
      'Half or all of it, by bank transfer or at the agency: no card is asked for here. The agency confirms as soon as it receives the money, and you get an email.',
    ],
  },
  {
    name: ['Lire', 'Read'],
    title: ['Le contrat arrive avant vous', 'The contract gets there before you'],
    text: [
      'L’agence le remplit avec vos papiers et vous envoie un lien. Vous le lisez chez vous, sans file d’attente derrière vous.',
      'The agency fills it in with your papers and sends you a link. You read it at home, with nobody waiting behind you.',
    ],
  },
  {
    name: ['Partir', 'Leave'],
    title: ['On fait le tour de la voiture ensemble', 'You walk around the car together'],
    text: [
      'Chaque rayure est placée sur le plan, avec sa photo. Compteur et carburant sont notés, vous signez, vous partez.',
      'Every scratch is placed on the plan, with its photo. Odometer and fuel are written down, you sign, you leave.',
    ],
  },
  {
    name: ['Rendre', 'Return'],
    title: ['Le même tour, puis la caution', 'The same walk, then the deposit'],
    text: [
      'L’état de retour est comparé à celui du départ. Rien de nouveau ? La caution est rendue et le contrat se ferme.',
      'The condition at the return is compared with the departure. Nothing new? The deposit is given back and the contract closes.',
    ],
  },
];

const mark = (kind: MarkDto['kind'], zone: MarkDto['zone'], x: number, y: number): MarkDto => ({
  id: zone,
  kind,
  zone,
  x,
  y,
  notedAt: '',
  photoFileId: null,
});

/** The five moments of a rental, in their order. The car drives to the one that is chosen. */
@Component({
  selector: 'fl-journey',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Car, CarPlan, Icon],
  template: `
    <h2>{{ t('Le trajet d’une location', 'The journey of a rental') }}</h2>
    <div class="road" role="tablist" [attr.aria-label]="t('Étapes', 'Steps')">
      <div class="car" [style.left.%]="at()" aria-hidden="true">
        <fl-car body="Hatch" paint="#f0765e" [rolling]="moving()" />
      </div>
      @for (stop of stops; track $index) {
        <button
          type="button"
          role="tab"
          [id]="'stop-' + $index"
          aria-controls="stop"
          [attr.aria-selected]="$index === stopped()"
          [tabindex]="$index === stopped() ? 0 : -1"
          (click)="drive($index)"
          (keydown)="key($event)"
        >
          <b>{{ $index + 1 }}</b>{{ t(...stop.name) }}
        </button>
      }
    </div>
    @let stop = stops[stopped()];
    <div class="panel" id="stop" role="tabpanel" [attr.aria-labelledby]="'stop-' + stopped()">
      @for (only of [stopped()]; track only) {
        <div class="words">
          <h3>{{ t(...stop.title) }}</h3>
          <p>{{ t(...stop.text) }}</p>
        </div>
        <div class="fl-sheet scene" aria-hidden="true">
          @switch (only) {
            @case (0) {
              <div class="days">
                @for (day of days; track day) {
                  <i [class.in]="day > 2 && day < 9">{{ day + 11 }}</i>
                }
                <span class="stone" style="left: 25%">{{ t('Départ', 'Pick-up') }}</span><span
                  class="stone back"
                  style="left: 71%"
                  >{{ t('Retour', 'Return') }}</span
                >
              </div>
              <p>
                <fl-icon name="check" />{{
                  t('Libre sur toute la période', 'Free for the whole period')
                }}
              </p>
            }
            @case (1) {
              <div class="clock">
                <svg viewBox="0 0 120 120">
                  <circle cx="60" cy="60" r="50" />
                  <circle class="left" cx="60" cy="60" r="50" pathLength="100" />
                </svg>
                <fl-icon name="key" />
              </div>
              <p>{{ t('Gardée pour vous', 'Kept for you') }}</p>
            }
            @case (2) {
              <div class="sheet">
                <b>{{ t('Contrat de location', 'Rental contract') }}</b><i></i><i></i
                ><i class="short"></i>
                <div><i></i><i></i></div>
                <i></i><i class="short"></i>
              </div>
            }
            @case (3) {
              <fl-car-plan paint="#f0765e" [known]="before" readonly />
            }
            @case (4) {
              <fl-car-plan paint="#f0765e" [known]="before" readonly />
              <p>
                <fl-icon name="shield" />{{
                  t('Rien de nouveau : caution rendue', 'Nothing new: deposit given back')
                }}
              </p>
            }
          }
        </div>
      }
    </div>
  `,
  styleUrl: './journey.scss',
})
export class Journey {
  protected readonly t = inject(I18n).t;
  protected readonly stops = STOPS;
  protected readonly days = Array.from({ length: 12 }, (_, index) => index);
  protected readonly before = [
    mark('Scratch', 'DoorsLeft', 0.5, 0.18),
    mark('Chip', 'Hood', 0.8, 0.52),
  ];
  protected readonly stopped = signal(0);
  protected readonly moving = signal(false);
  protected readonly at = computed(() => ((this.stopped() + 0.5) / STOPS.length) * 100);
  private parking = 0;

  protected drive(stop: number): void {
    if (stop === this.stopped()) return;
    this.stopped.set(stop);
    this.moving.set(true);
    clearTimeout(this.parking);
    this.parking = window.setTimeout(() => this.moving.set(false), 900);
  }

  protected key(event: KeyboardEvent): void {
    const step = { ArrowRight: 1, ArrowLeft: -1 }[event.key];
    if (!step) return;
    event.preventDefault();
    const next = (this.stopped() + step + STOPS.length) % STOPS.length;
    this.drive(next);
    document.getElementById(`stop-${next}`)?.focus();
  }
}
