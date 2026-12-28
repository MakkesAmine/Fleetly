import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { I18n } from '../../core/i18n';
import { Session } from '../../core/session';
import { BookingBar } from '../../ui/booking-bar';
import { Icon, IconName } from '../../ui/icon';

type Words = [fr: string, en: string];
const TOOLS: { icon: IconName; name: Words; text: Words }[] = [
  {
    icon: 'pen',
    name: ['Contrats prêts à signer', 'Contracts ready to sign'],
    text: [
      'Le contrat se remplit depuis la réservation, s’imprime ou s’envoie par lien, puis se signe à l’écran ou sur papier.',
      'The contract is filled in from the reservation, printed or sent as a link, then signed on the screen or on paper.',
    ],
  },
  {
    icon: 'mail',
    name: ['Messages qui partent seuls', 'Messages that leave by themselves'],
    text: [
      'Demande reçue, paiement, contrat, rappel du départ et du retour : le client est prévenu par e-mail, et par WhatsApp s’il est d’accord.',
      'Request received, payment, contract, pick-up and return reminders: the customer is told by email, and on WhatsApp if they agree.',
    ],
  },
  {
    icon: 'pin',
    name: ['Voitures suivies sur la carte', 'Cars followed on the map'],
    text: [
      'Position, vitesse et trajet pendant la location. Une alerte part si la voiture sort de la zone ou roule trop vite.',
      'Position, speed and route during the rental. An alert goes off if the car leaves the zone or drives too fast.',
    ],
  },
  {
    icon: 'paper',
    name: ['Factures aux règles tunisiennes', 'Invoices by Tunisian rules'],
    text: [
      'TVA, prélèvement par jour loué et timbre sont calculés et numérotés sans trou. Le registre s’exporte en un clic.',
      'VAT, levy per rental day and stamp duty are computed, with numbers in sequence. The register is exported in one click.',
    ],
  },
  {
    icon: 'money',
    name: ['Ce que chaque voiture rapporte', 'What each car brings in'],
    text: [
      'Recettes, dépenses et part du temps louée, voiture par voiture et mois par mois.',
      'Revenue, expenses and share of time rented, car by car and month by month.',
    ],
  },
  {
    icon: 'person',
    name: ['Une équipe, deux niveaux d’accès', 'One team, two levels of access'],
    text: [
      'L’employé gère les clés et l’atelier. Les prix, les comptes et le journal restent à l’administrateur.',
      'Employees handle keys and workshop. Prices, accounts and the journal stay with the administrator.',
    ],
  },
  {
    icon: 'store',
    name: ['Votre vitrine en ligne', 'Your storefront online'],
    text: [
      'Vos clients réservent sur votre page, avec vos prix de saison et vos conditions.',
      'Your customers book on your own page, with your season prices and your terms.',
    ],
  },
];

/** What the service does behind the counter. First its heart, to try: a breakdown that costs no customer. */
@Component({
  selector: 'fl-for-agencies',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [BookingBar, Icon, MatButton, RouterLink],
  template: `
    <div class="head">
      <h2>
        {{
          t(
            'Un seul calendrier pour les clients, les clés et l’atelier',
            'One calendar for customers, keys and workshop'
          )
        }}
      </h2>
      <p>
        {{
          t(
            'Une voiture n’est jamais promise deux fois. Quand elle tombe en panne, ses clients changent de voiture au même prix. Essayez.',
            'A car is never promised twice. When it breaks down, its customers change car at the same price. Try it.'
          )
        }}
      </p>
      <button matButton="filled" [class.fl-stop-button]="!broken()" (click)="broken.set(!broken())">
        {{
          broken()
            ? t('Réparer la Clio', 'Repair the Clio')
            : t('Mettre la Clio en panne', 'Break the Clio down')
        }}
      </button>
    </div>
    <div class="fl-sheet board" [class.broken]="broken()">
      @for (car of cars; track car.key) {
        <div class="car">
          <img
            [src]="'/cars/' + car.key + '-t.webp'"
            alt=""
            loading="lazy"
            width="320"
            height="180"
          /><b>{{ car.name }}</b>
        </div>
      }
      <div class="lanes">
        <fl-booking-bar state="out" style="left: 0; width: 31%">Sami K.</fl-booking-bar>
        <fl-booking-bar class="moved" state="booked" style="left: 45%; width: 40%"
          >Amira B.</fl-booking-bar
        >
        <fl-booking-bar class="stop" state="breakdown" style="left: 34%; width: 62%">{{
          t('Panne', 'Breakdown')
        }}</fl-booking-bar>
        <fl-booking-bar class="second" state="returned" style="left: 3%; width: 34%"
          >Nour H.</fl-booking-bar
        >
        <fl-booking-bar class="third" state="workshop" style="left: 10%; width: 25%">{{
          t('Pneus', 'Tyres')
        }}</fl-booking-bar>
        <fl-booking-bar class="third" state="booked" style="left: 41%; width: 53%"
          >Karim S.</fl-booking-bar
        >
      </div>
      <p aria-live="polite">
        {{
          broken()
            ? t(
                'Amira part avec la Peugeot 208, même catégorie, prix inchangé. Elle est prévenue.',
                'Amira leaves with the Peugeot 208, same class, same price. She is informed.'
              )
            : t('Amira attend la Clio.', 'Amira is waiting for the Clio.')
        }}
      </p>
    </div>
    <ul>
      @for (tool of tools; track tool.icon) {
        <li>
          <fl-icon [name]="tool.icon" />
          <h3>{{ t(...tool.name) }}</h3>
          <p>{{ t(...tool.text) }}</p>
        </li>
      }
      <li class="doors">
        <a matButton="filled" routerLink="/new-agency">{{
          t('Ouvrir mon agence', 'Open my agency')
        }}</a>
        @if (!session.account()) {
          <a matButton="outlined" routerLink="/sign-in">{{
            t('Entrer dans l’espace de l’agence', 'Enter the agency office')
          }}</a>
        }
      </li>
    </ul>
  `,
  styles: `
    :host {
      display: grid;
      grid-template-columns: minmax(0, 1fr) minmax(0, 1.25fr);
      gap: 34px clamp(30px, 5vw, 90px);
      align-items: center;
      padding: clamp(48px, 7vw, 104px) var(--side);
    }
    h2 {
      font-size: clamp(29px, 3.4vw, 50px);
    }
    .head p {
      max-width: 48ch;
      margin: 16px 0 22px;
      font-size: 18px;
    }
    .board {
      display: grid;
      grid-template-columns: clamp(92px, 11vw, 150px) minmax(0, 1fr);
      gap: 12px 18px;
      padding: 22px;
    }
    .car {
      grid-column: 1;
      height: 78px;
      line-height: 1.2;
    }
    .car img {
      display: block;
      width: 84px;
      height: 47px;
      margin-bottom: 4px;
      border-radius: 9px;
      object-fit: cover;
    }
    .car b {
      font-size: 14.5px;
      font-weight: 640;
    }
    .lanes {
      position: relative;
      grid-row: 1 / 4;
      grid-column: 2;
      background:
        repeating-linear-gradient(90deg, rgb(11 59 70 / 0.08) 0 1px, transparent 1px 14.285%),
        repeating-linear-gradient(180deg, transparent 0 78px, transparent 78px 90px);
    }
    .lanes fl-booking-bar {
      position: absolute;
      top: 6px;
      transition:
        top 0.75s var(--fl-soft),
        opacity 0.35s,
        scale 0.5s var(--fl-soft);
    }
    .lanes .second {
      top: 96px;
    }
    .lanes .third {
      top: 186px;
    }
    .lanes .stop {
      opacity: 0;
      scale: 0 1;
      transform-origin: 0 50%;
    }
    .broken .stop {
      opacity: 1;
      scale: 1;
    }
    .broken .moved {
      top: 96px;
    }
    .board p {
      grid-column: 1 / -1;
      padding-top: 13px;
      border-top: 2px dashed var(--fl-line);
      font-weight: 600;
    }
    ul {
      grid-column: 1 / -1;
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(min(100%, 300px), 1fr));
      gap: 30px clamp(26px, 4vw, 60px);
      margin: 34px 0 0;
      padding: 0;
      list-style: none;
    }
    li {
      display: grid;
      grid-template-columns: 30px 1fr;
      gap: 4px 14px;
    }
    .doors {
      display: flex;
      flex-wrap: wrap;
      gap: 12px;
      align-items: center;
    }
    /* Seven tools, then the doors: they fill the last row of the three columns */
    @media (min-width: 1100px) {
      .doors {
        grid-column: span 2;
      }
    }
    li fl-icon {
      grid-row: 1 / 3;
      width: 30px;
      height: 30px;
      color: #1784c4;
    }
    h3 {
      font: 720 20px/1.25 var(--fl-display);
      font-stretch: 98%;
    }
    li p {
      margin: 0;
      color: #41545c;
    }
    @media (max-width: 900px) {
      :host {
        grid-template-columns: minmax(0, 1fr);
      }
    }
  `,
})
export class ForAgencies {
  protected readonly t = inject(I18n).t;
  protected readonly session = inject(Session);
  protected readonly tools = TOOLS;
  protected readonly cars = [
    { key: 'renault-clio', name: 'Renault Clio' },
    { key: 'peugeot-208', name: 'Peugeot 208' },
    { key: 'dacia-duster', name: 'Dacia Duster' },
  ];
  protected readonly broken = signal(false);
}
