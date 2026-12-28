import { httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButton } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { kept } from '../core/api';
import type { OfficeReservation, TodayDto } from '../core/api.types';
import { Format } from '../core/format';
import { I18n } from '../core/i18n';
import { Labels } from '../core/labels';
import { Live } from '../core/live';
import { pageTitle } from '../core/page-title';
import { CarPhoto } from '../ui/car-photo';
import { Plate } from '../ui/plate';
import { Office } from './office';

/** The morning page: which keys leave, which cars come back, what may go wrong. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CarPhoto, MatButton, Plate, RouterLink],
  template: `
    @if (today(); as day) {
      <div class="fl-page-head">
        <div>
          <h1>{{ format.longDay(day.day) }}</h1>
          <p>
            {{
              i18n.count(day.departures.length, ['départ', 'départs'], ['departure', 'departures'])
            }}, {{ i18n.count(day.returns.length, ['retour', 'retours'], ['return', 'returns']) }}.
            {{
              i18n.count(
                day.onTheRoad,
                ['voiture sur la route', 'voitures sur la route'],
                ['car on the road', 'cars on the road']
              )
            }}, {{ day.inWorkshop }} {{ t("à l'atelier,", 'in the workshop,') }}
            {{ day.fleet - day.onTheRoad - day.inWorkshop }}
            {{ t("à l'agence.", 'at the agency.') }}
            @if (day.openAlerts) {
              <a class="fl-link" [routerLink]="office.page('alerts')">{{
                i18n.count(
                  day.openAlerts,
                  ['alerte ouverte', 'alertes ouvertes'],
                  ['open alert', 'open alerts']
                )
              }}</a>
            }
          </p>
        </div>
      </div>
      @if (day.firstSteps; as first) {
        <section class="fl-sheet first">
          <h2>{{ t('Trois pas pour ouvrir', 'Three steps to open') }}</h2>
          <ol>
            <li [class.done]="first.vehicle">
              <a class="fl-link" [routerLink]="office.page('fleet')">{{
                t('Ajouter votre première voiture', 'Add your first car')
              }}</a>
              <span>{{
                t(
                  'Elle apparaît aussitôt sur votre vitrine, avec les prix de sa catégorie.',
                  'It appears at once on your storefront, with the prices of its class.'
                )
              }}</span>
            </li>
            <li [class.done]="first.bank">
              <a class="fl-link" [routerLink]="office.page('settings')">{{
                t('Donner votre RIB', 'Give your bank account')
              }}</a>
              <span>{{
                t(
                  'Vos clients peuvent alors payer par virement, pas seulement à l’agence.',
                  'Your customers can then pay by transfer, not only at the agency.'
                )
              }}</span>
            </li>
            <li [class.done]="first.team">
              <a class="fl-link" [routerLink]="office.page('team')">{{
                t('Inviter votre équipe', 'Invite your team')
              }}</a>
              <span>{{
                t(
                  'Chacun a son compte. Vous choisissez qui voit les prix et l’argent.',
                  'Each person has an account. You choose who sees prices and money.'
                )
              }}</span>
            </li>
          </ol>
          <p class="fl-quiet">
            {{ t('Vérifiez aussi vos', 'Also check your') }}
            <a class="fl-link" [routerLink]="office.page('prices')">{{ t('prix', 'prices') }}</a>
            {{
              t(': ceux du départ sont des exemples.', ': the ones you start with are examples.')
            }}
          </p>
        </section>
      }
      @if (day.fleet) {
        <div class="share" role="img" [attr.aria-label]="day.onTheRoad + ' / ' + day.fleet">
          <i class="out" [style.flex]="day.onTheRoad"></i
          ><i class="shop" [style.flex]="day.inWorkshop"></i>
          <i class="free" [style.flex]="day.fleet - day.onTheRoad - day.inWorkshop"></i>
        </div>
      }
      @if (day.late.length) {
        <section class="fl-notice alert">
          <h2>
            {{
              i18n.count(
                day.late.length,
                ['client en retard', 'clients en retard'],
                ['late customer', 'late customers']
              )
            }}
          </h2>
          @for (r of day.late; track r.id) {
            <p>
              <a [routerLink]="office.page('reservations', r.id)">{{ r.customerName }}</a>,
              {{ r.vehicleName }}, {{ t('attendu', 'expected') }} {{ format.moment(r.endsAt) }}.
              {{ r.customerPhone }}
            </p>
          }
        </section>
      }
      @if (day.risks.length) {
        <section class="fl-notice">
          <h2>{{ t('À régler avant le départ', 'To settle before departure') }}</h2>
          @for (risk of day.risks; track risk.reservation.id) {
            <p>
              <a [routerLink]="office.page('reservations', risk.reservation.id)">{{
                risk.reservation.customerName
              }}</a>, {{ format.moment(risk.reservation.startsAt) }}{{ t(' :', ':') }}
              @if (risk.reason === 'CarStillOut') {
                {{ risk.reservation.vehicleName }}
                {{ t('est encore chez un client en retard', 'is still with a late customer') }} ({{
                  risk.lateCode
                }}).
              } @else {
                {{ t('un papier de', 'a paper of') }} {{ risk.reservation.vehicleName }}
                {{ t('expire avant le retour.', 'expires before the return.') }}
              }
            </p>
          }
        </section>
      }
      @if (day.unpaid.length) {
        <section class="fl-notice">
          <h2>{{ t('Demandes à confirmer', 'Requests to confirm') }}</h2>
          @for (r of day.unpaid; track r.id) {
            <p>
              <a [routerLink]="office.page('reservations', r.id)">{{ r.customerName }}</a>,
              {{ r.vehicleName }}, {{ format.moment(r.startsAt) }}.
              @if (r.transferDeclaredAt) {
                {{ t('Virement annoncé, référence', 'Transfer announced, reference') }}
                {{ r.transferReference }}.
              } @else {
                {{ t('Paiement attendu', 'Payment expected') }} {{ labels.way(r.paymentWay) }}
                {{ t('avant', 'before') }} {{ format.moment(r.expiresAt!) }}.
              }
            </p>
          }
        </section>
      }
      <div class="sides">
        <section class="fl-sheet">
          <h2>{{ t('Départs', 'Departures') }}</h2>
          <ul class="fl-lanes">
            @for (r of day.departures; track r.id) {
              <li>
                <time class="fl-num">{{ hour(r.startsAt, day.day) }}</time>
                <fl-car-photo
                  [photo]="r.photoKey"
                  [body]="r.body"
                  [paint]="r.paint"
                  sizes="112px"
                />
                <span
                  ><a [routerLink]="office.page('reservations', r.id)">{{ r.customerName }}</a
                  >{{ r.vehicleName }}<br /><fl-plate [plate]="r.plate"
                /></span>
                <a
                  matButton="filled"
                  [routerLink]="office.page('reservations', r.id, 'departure')"
                  >{{ t('Remettre les clés', 'Hand over the keys') }}</a
                >
              </li>
            } @empty {
              <li class="fl-empty">{{ t("Aucun départ aujourd'hui.", 'No departure today.') }}</li>
            }
          </ul>
        </section>
        <section class="fl-sheet">
          <h2>{{ t('Retours', 'Returns') }}</h2>
          <ul class="fl-lanes">
            @for (r of day.returns; track r.id) {
              <li>
                <time class="fl-num">{{ hour(r.endsAt, day.day) }}</time>
                <fl-car-photo
                  [photo]="r.photoKey"
                  [body]="r.body"
                  [paint]="r.paint"
                  sizes="112px"
                />
                <span
                  ><a [routerLink]="office.page('reservations', r.id)">{{ r.customerName }}</a
                  >{{ r.vehicleName }}<br /><fl-plate [plate]="r.plate"
                /></span>
                <a
                  matButton="outlined"
                  [routerLink]="office.page('reservations', r.id, 'return')"
                  >{{ t('Reprendre la voiture', 'Take the car back') }}</a
                >
              </li>
            } @empty {
              <li class="fl-empty">{{ t("Aucun retour aujourd'hui.", 'No return today.') }}</li>
            }
          </ul>
        </section>
      </div>
    } @else {
      <h1 class="fl-visually-hidden">{{ t("Aujourd'hui", 'Today') }}</h1>
      <div class="fl-loading"></div>
    }
  `,
  styles: `
    h1::first-letter {
      text-transform: uppercase;
    }
    h2 {
      font-size: 22px;
    }
    .share {
      display: flex;
      gap: 3px;
      height: 14px;
      margin-bottom: 26px;
    }
    .share i {
      border-radius: 7px;
    }
    .out {
      background: var(--fl-petrol);
    }
    .shop {
      background: repeating-linear-gradient(-45deg, #8fa6ae 0 5px, #dce6e9 5px 10px);
    }
    .free {
      background: var(--fl-azure);
    }
    .fl-notice {
      margin-bottom: 18px;
    }
    .first {
      margin-bottom: 26px;
    }
    .first ol {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(min(100%, 250px), 1fr));
      gap: 18px 34px;
      margin: 0 0 16px;
      padding: 0;
      counter-reset: step;
      list-style: none;
    }
    .first li {
      display: grid;
      grid-template-columns: 34px minmax(0, 1fr);
      gap: 0 14px;
      align-items: start;
      counter-increment: step;
    }
    .first li::before {
      content: counter(step);
      grid-row: 1 / 3;
      display: grid;
      place-items: center;
      width: 34px;
      height: 34px;
      border-radius: 50%;
      box-shadow: inset 0 0 0 2px var(--fl-petrol);
      font: 750 17px/1 var(--fl-display);
    }
    .first li.done::before {
      content: '✓';
      background: var(--fl-petrol);
      color: var(--fl-white);
    }
    .first li.done span {
      display: none;
    }
    .first span {
      color: #41545c;
      font-size: 15px;
    }
    .fl-notice h2 {
      margin-bottom: 6px;
      font-size: 19px;
    }
    .sides {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(min(100%, 470px), 1fr));
      gap: 18px;
      margin-top: 8px;
    }
    .sides > * {
      container-type: inline-size;
    }
    .sides li:not(.fl-empty) {
      display: grid;
      grid-template-columns: 58px 108px minmax(0, 1fr) auto;
      gap: 6px 14px;
      align-items: center;
    }
    time {
      font: 760 22px/1.05 var(--fl-display);
      font-stretch: 76%;
    }
    span > a {
      display: block;
      color: inherit;
      font-size: 17px;
      font-weight: 650;
    }
    .fl-notice a {
      color: inherit;
      font-weight: 650;
    }
    @container (max-width: 610px) {
      .sides li:not(.fl-empty) {
        grid-template-columns: 58px 124px minmax(0, 1fr);
      }
      li > :is(time, fl-car-photo) {
        grid-row: 1 / 3;
      }
      li > a {
        grid-column: 3;
        justify-self: start;
      }
    }
    @container (max-width: 400px) {
      .sides li:not(.fl-empty) {
        grid-template-columns: 58px minmax(0, 1fr);
      }
      li > :is(time, fl-car-photo) {
        grid-row: auto;
      }
      li > :not(time) {
        grid-column: 2;
      }
      fl-car-photo {
        width: 150px;
      }
    }
  `,
})
export default class Today {
  protected readonly i18n = inject(I18n);
  protected readonly t = this.i18n.t;
  protected readonly format = inject(Format);
  protected readonly labels = inject(Labels);
  protected readonly office = inject(Office);
  private readonly resource = httpResource<TodayDto>(() =>
    this.office.slug() ? this.office.api('today') : undefined,
  );
  protected readonly today = kept(this.resource);

  constructor() {
    pageTitle(() => this.t("Aujourd'hui", 'Today'));
    inject(Live)
      .calendar.pipe(takeUntilDestroyed())
      .subscribe(() => this.resource.reload());
  }

  /** The hour alone today, the day as well when it was planned earlier. */
  protected hour(at: OfficeReservation['startsAt'], today: string): string {
    const day =
      this.format.shortDay(at) === this.format.shortDay(today) ? '' : `${this.format.day(at)} `;
    return day + this.format.time(at);
  }
}
