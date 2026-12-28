import { httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { kept } from '../core/api';
import type { CustomerReservation } from '../core/api.types';
import { Format } from '../core/format';
import { I18n } from '../core/i18n';
import { Labels } from '../core/labels';
import { pageTitle } from '../core/page-title';
import { CarPhoto } from '../ui/car-photo';
import { Agency } from './agency';
import { AgencyHeader } from './agency-header';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [AgencyHeader, CarPhoto, MatButton, RouterLink],
  template: `
    <fl-agency-header />
    <main>
      <h1>{{ t('Mes réservations', 'My reservations') }}</h1>
      @if (reservations(); as reservations) {
        <ul class="fl-lanes">
          @for (reservation of reservations; track reservation.id) {
            <li>
              <a [routerLink]="[reservation.id]">
                <fl-car-photo
                  [photo]="reservation.car.photoKey"
                  [body]="reservation.car.body"
                  [paint]="reservation.car.paint"
                  sizes="170px"
                />
                <span>
                  <strong>{{ reservation.car.name }}</strong>
                  {{ format.moment(reservation.startsAt) }} {{ t('au', 'to') }}
                  {{ format.moment(reservation.endsAt) }}
                </span>
                <span class="fl-state" [attr.data-state]="reservation.status">{{
                  labels.status(reservation.status)
                }}</span>
                <b class="fl-num">{{ format.money(reservation.totalMillimes) }}</b>
              </a>
            </li>
          } @empty {
            <li class="fl-empty">
              <p>
                {{ t('Aucune réservation chez', 'No reservation with') }} {{ agency.profile()?.name
                }}{{ t(' pour le moment.', ' yet.') }}
              </p>
              <a matButton="filled" [routerLink]="['/a', agency.slug()]">{{
                t('Choisir une voiture', 'Choose a car')
              }}</a>
            </li>
          }
        </ul>
      } @else if (!resource.error()) {
        <div class="fl-loading"></div>
      }
    </main>
  `,
  styles: `
    main {
      padding: 18px clamp(18px, 4vw, 56px) 72px;
    }
    h1 {
      margin-bottom: 18px;
      font-size: clamp(32px, 4.4vw, 58px);
    }
    li a:not([matButton]) {
      display: grid;
      grid-template-columns: 170px minmax(200px, 1fr) 190px 150px;
      gap: 24px;
      align-items: center;
      color: inherit;
      text-decoration: none;
    }
    li a:hover strong {
      text-decoration: underline;
      text-underline-offset: 3px;
    }
    strong {
      display: block;
      font-size: 19px;
    }
    b {
      text-align: right;
    }
    .fl-empty p {
      margin-bottom: 14px;
    }
    @media (max-width: 820px) {
      li a:not([matButton]) {
        grid-template-columns: 96px 1fr;
        gap: 6px 16px;
      }
      fl-car-photo {
        grid-row: 1 / 4;
      }
      .fl-state,
      b {
        grid-column: 2;
        text-align: left;
      }
    }
  `,
})
export default class MyReservations {
  protected readonly t = inject(I18n).t;
  protected readonly format = inject(Format);
  protected readonly labels = inject(Labels);
  protected readonly agency = inject(Agency);
  protected readonly resource = httpResource<CustomerReservation[]>(() =>
    this.agency.slug() ? `/api/agencies/${this.agency.slug()}/me/reservations` : undefined,
  );
  protected readonly reservations = kept(this.resource);

  constructor() {
    pageTitle(() => this.t('Mes réservations', 'My reservations'));
  }
}
