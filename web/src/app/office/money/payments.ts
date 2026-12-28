import { httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, linkedSignal, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButton } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { kept } from '../../core/api';
import type { PaymentMonth } from '../../core/api.types';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { Labels } from '../../core/labels';
import { Live } from '../../core/live';
import { pageTitle } from '../../core/page-title';
import { MonthTurn } from '../../ui/month-turn';
import { Office } from '../office';

const PAGE = 40;

/** What is still to receive or to give back, whatever its date, then the register of the month. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButton, MonthTurn, RouterLink],
  template: `
    <div class="fl-page-head">
      <div>
        <h1>{{ t('Paiements', 'Payments') }}</h1>
        <p>
          {{
            t(
              'Les clients paient par virement ou à l’agence. Chaque somme se note sur sa réservation.',
              'Customers pay by bank transfer or at the agency. Each amount is recorded on its reservation.'
            )
          }}
        </p>
      </div>
      <fl-month-turn [(month)]="month" />
    </div>
    @if (data(); as d) {
      <div class="sides">
        <section class="fl-sheet">
          <h2>{{ t('À recevoir', 'To receive') }}</h2>
          <ul class="fl-lanes">
            @for (row of d.toReceive; track row.reservationId) {
              <li>
                <span>
                  <a [routerLink]="office.page('reservations', row.reservationId)">{{
                    row.customerName
                  }}</a>
                  {{ row.vehicleName }}, {{ t('départ', 'departure') }}
                  {{ format.moment(row.startsAt) }}
                  @if (row.status === 'PendingPayment') {
                    <small
                      class="fl-state"
                      [attr.data-state]="row.transferDeclaredAt ? 'Soon' : 'Pending'"
                    >
                      @if (row.transferDeclaredAt) {
                        {{ t('Virement annoncé, référence', 'Transfer announced, reference') }}
                        {{ row.transferReference }}
                      } @else {
                        {{ t('Demande à confirmer avant', 'Request to confirm before') }}
                        {{ format.moment(row.expiresAt!) }}
                      }
                    </small>
                  }
                </span>
                <b class="fl-num">{{ format.money(row.amountMillimes) }}</b>
              </li>
            } @empty {
              <li class="fl-empty">{{ t('Tout est payé.', 'Everything is paid.') }}</li>
            }
          </ul>
        </section>
        <section class="fl-sheet">
          <h2>{{ t('À rendre', 'To give back') }}</h2>
          <ul class="fl-lanes">
            @for (row of d.toRefund; track row.reservationId) {
              <li>
                <span>
                  <a [routerLink]="office.page('reservations', row.reservationId)">{{
                    row.customerName
                  }}</a>
                  {{ row.code }}, {{ labels.status(row.status).toLowerCase() }}.
                  {{ row.customerPhone }}
                </span>
                <b class="fl-num">{{ format.money(row.amountMillimes) }}</b>
              </li>
            } @empty {
              <li class="fl-empty">
                {{ t('Rien à rendre à un client.', 'Nothing to give back to a customer.') }}
              </li>
            }
          </ul>
        </section>
      </div>
      <h2>{{ t('Registre du mois', 'Register of the month') }}</h2>
      @if (d.totals.length) {
        <dl class="totals">
          @for (total of d.totals; track total.method) {
            <div>
              <dt>{{ labels.method(total.method) }}</dt>
              <dd>
                {{ format.money(total.receivedMillimes) }}
                @if (total.refundedMillimes) {
                  <small
                    >{{ t('dont rendus', 'given back') }}
                    {{ format.money(total.refundedMillimes) }}</small
                  >
                }
              </dd>
            </div>
          }
        </dl>
      }
      <div
        class="fl-table-box"
        tabindex="0"
        role="group"
        [attr.aria-label]="t('Tableau, défilable', 'Table, scrollable')"
      >
        <table class="fl-table">
          <thead>
            <tr>
              <th>{{ t('Date', 'Date') }}</th>
              <th>{{ t('Client', 'Customer') }}</th>
              <th>{{ t('Moyen', 'Means') }}</th>
              <th class="right">{{ t('Reçu', 'Received') }}</th>
              <th class="right">{{ t('Rendu', 'Given back') }}</th>
            </tr>
          </thead>
          <tbody>
            @for (row of d.items.slice(0, shown()); track row.id) {
              <tr [class.void]="row.corrected">
                <td class="fl-num">{{ format.shortDay(row.at) }} {{ format.time(row.at) }}</td>
                <td>
                  {{ row.customerName }}<br /><a
                    class="fl-link"
                    [routerLink]="office.page('reservations', row.reservationId)"
                    >{{ row.reservationCode }}</a
                  >
                </td>
                <td>
                  {{ labels.method(row.method) }}
                  @if (row.reference || row.note) {
                    <br /><span class="fl-quiet">{{
                      row.reference + (row.reference && row.note ? ', ' : '') + row.note
                    }}</span>
                  }
                </td>
                <td class="right amount">
                  {{ row.direction === 'In' ? format.money(row.amountMillimes) : '' }}
                </td>
                <td class="right amount">
                  {{ row.direction === 'Out' ? format.money(row.amountMillimes) : '' }}
                </td>
              </tr>
            } @empty {
              <tr>
                <td colspan="5" class="fl-quiet">
                  {{ t('Aucun paiement ce mois-ci.', 'No payment this month.') }}
                </td>
              </tr>
            }
          </tbody>
        </table>
      </div>
      @if (d.items.length > shown()) {
        <p class="more">
          <button matButton="outlined" (click)="shown.set(shown() + PAGE)">
            {{ t('Voir la suite', 'Show more') }} ({{ d.items.length - shown() }})
          </button>
        </p>
      }
    } @else {
      <div class="fl-loading"></div>
    }
  `,
  styles: `
    .sides {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(min(100%, 430px), 1fr));
      gap: 18px;
      align-items: start;
      margin-bottom: 34px;
    }
    .sides ul {
      max-height: 460px;
      overflow-y: auto;
    }
    li:not(.fl-empty) {
      display: grid;
      grid-template-columns: minmax(0, 1fr) auto;
      gap: 4px 18px;
      align-items: center;
    }
    li a {
      display: block;
      color: inherit;
      font-size: 17px;
      font-weight: 650;
    }
    small.fl-state {
      display: block;
      margin-top: 4px;
      font-size: 14px;
    }
    .sides b {
      font: 720 19px/1.2 var(--fl-display);
      font-stretch: 86%;
    }
    h2 {
      font-size: 22px;
    }
    .totals {
      display: flex;
      flex-wrap: wrap;
      gap: 10px 44px;
      margin: 12px 0 18px;
    }
    .totals dt {
      color: var(--fl-grey);
    }
    .totals dd {
      margin: 0;
      font: 740 24px/1.15 var(--fl-display);
      font-stretch: 84%;
    }
    .totals small {
      display: block;
      color: var(--fl-grey);
      font: 500 14px/1.4 var(--fl-text);
    }
    .more {
      margin-top: 18px;
    }
    .void .amount {
      color: var(--fl-grey);
      text-decoration: line-through;
    }
  `,
})
export default class Payments {
  protected readonly t = inject(I18n).t;
  protected readonly format = inject(Format);
  protected readonly labels = inject(Labels);
  protected readonly office = inject(Office);
  protected readonly month = signal(this.format.today().slice(0, 7));
  protected readonly PAGE = PAGE;
  protected readonly shown = linkedSignal({ source: this.month, computation: () => PAGE });
  private readonly resource = httpResource<PaymentMonth>(() =>
    this.office.slug()
      ? { url: this.office.api('payments'), params: { month: this.month() } }
      : undefined,
  );
  protected readonly data = kept(this.resource);

  constructor() {
    pageTitle(() => this.t('Paiements', 'Payments'));
    inject(Live)
      .calendar.pipe(takeUntilDestroyed())
      .subscribe(() => this.resource.reload());
  }
}
