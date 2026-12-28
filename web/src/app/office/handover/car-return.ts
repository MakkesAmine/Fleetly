import { httpResource } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  debounced,
  inject,
  input,
  linkedSignal,
  signal,
  viewChild,
} from '@angular/core';
import { MatButton } from '@angular/material/button';
import { Router, RouterLink } from '@angular/router';
import { Api, kept } from '../../core/api';
import type {
  MarkInput,
  OfficeReservationDetail,
  ReturnPreview,
  ReturnResult,
} from '../../core/api.types';
import { explain } from '../../core/errors';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { pageTitle } from '../../core/page-title';
import { CarPlan } from '../../ui/car-plan';
import { FuelGauge } from '../../ui/fuel-gauge';
import { MoneyField } from '../../ui/money-field';
import { Receipt } from '../../ui/receipt';
import { Say } from '../../ui/say';
import { Office } from '../office';
import { Photos } from './photos';

/** The car comes back: readings, new damage, what is owed, and the deposit given back. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CarPlan, FuelGauge, MatButton, MoneyField, Receipt, RouterLink],
  providers: [Photos],
  template: `
    @if (detail(); as d) {
      @let r = d.reservation;
      <div class="fl-page-head">
        <div>
          <h1>{{ t('Retour de la voiture', 'Return of the car') }}</h1>
          <p>
            {{ r.customerName }}, {{ r.vehicleName }}, {{ t('attendu', 'expected') }}
            {{ format.moment(r.endsAt) }}
          </p>
        </div>
        <a class="fl-link" [routerLink]="office.page('reservations', r.id)">{{
          t('Revenir à la réservation', 'Back to the reservation')
        }}</a>
      </div>
      @if (r.status !== 'InProgress') {
        <p class="fl-notice">
          {{ t('Cette voiture n’est pas chez un client.', 'This car is not with a customer.') }}
        </p>
      } @else {
        <div class="sides">
          <ol class="steps">
            <li [class.ok]="kmOk()">
              <h2>{{ t('Compteur et carburant', 'Odometer and fuel') }}</h2>
              <div class="meters">
                <label class="fl-label">
                  {{ t('Kilométrage', 'Odometer') }}
                  <input
                    #odometer
                    class="fl-input"
                    type="number"
                    inputmode="numeric"
                    [min]="d.vehicleOdometerKm"
                    [value]="km()"
                    (input)="km.set(+odometer.value)"
                  />
                </label>
                @if (!kmOk()) {
                  <p class="fl-error">
                    {{ t('Au départ, le compteur était à', 'At departure, the odometer was at') }}
                    {{ format.km(d.vehicleOdometerKm) }}.
                  </p>
                } @else if (preview(); as seen) {
                  <p class="fl-quiet">
                    {{ format.km(seen.kmDriven) }} {{ t('parcourus.', 'driven.') }}
                  </p>
                }
                <fl-fuel-gauge [(eighths)]="fuel" />
              </div>
            </li>
            <li class="ok">
              <h2>{{ t('Nouveaux dégâts', 'New damage') }}</h2>
              <fl-car-plan
                [paint]="r.paint"
                [known]="d.openMarks"
                [(marks)]="marks"
                [upload]="upload"
              />
              @if (marks().length) {
                <p class="missing">
                  {{
                    t(
                      'Un dossier de dégât sera ouvert, et la voiture proposée à l’atelier.',
                      'A damage case will be opened, and the car offered to the workshop.'
                    )
                  }}
                </p>
              }
            </li>
            <li [class.ok]="!keeping() || reason().trim().length > 2">
              <h2>{{ t('Caution', 'Deposit') }}</h2>
              <fl-money-field
                [label]="t('À garder sur la caution', 'To keep from the deposit')"
                [(millimes)]="keeping"
                [max]="d.depositMillimes"
              />
              @if (keeping()) {
                <label class="fl-label">
                  {{ t('Pourquoi, écrit pour le client', 'Why, written for the customer') }}
                  <input
                    #why
                    class="fl-input"
                    type="text"
                    maxlength="500"
                    [value]="reason()"
                    (input)="reason.set(why.value)"
                  />
                </label>
              }
              <p class="missing">
                {{ format.money(d.depositMillimes - keeping()) }}
                {{ t('sont rendus au client.', 'are given back to the customer.') }}
              </p>
            </li>
            <li class="ok">
              <h2>{{ t('Remarque', 'Note') }}</h2>
              <textarea
                class="fl-input"
                maxlength="1000"
                #words
                (input)="note.set(words.value)"
                [attr.aria-label]="t('Remarque', 'Note')"
              ></textarea>
            </li>
          </ol>
          <aside class="fl-sheet fl-stack">
            <h2>{{ t('Ce que le client doit encore', 'What the customer still owes') }}</h2>
            @if (preview(); as seen) {
              @if (seen.bill.isEmpty) {
                <p>
                  {{
                    t(
                      'Rien. La voiture est à l’heure et le plein est fait.',
                      'Nothing. The car is on time and the tank is as it left.'
                    )
                  }}
                </p>
              } @else {
                <table class="fl-sum">
                  <tbody>
                    @if (seen.lateDays) {
                      <tr>
                        <td>
                          {{
                            i18n.count(
                              seen.lateDays,
                              ['jour de retard', 'jours de retard'],
                              ['late day', 'late days']
                            )
                          }}
                          {{ t('à', 'at') }} {{ format.money(seen.bill.lateDailyRateMillimes) }}
                        </td>
                        <td>{{ format.money(seen.lateDays * seen.bill.lateDailyRateMillimes) }}</td>
                      </tr>
                    }
                    @if (seen.missingFuelEighths) {
                      <tr>
                        <td>
                          {{ t('Carburant manquant', 'Missing fuel') }},
                          {{ format.fuel(seen.missingFuelEighths) }}
                        </td>
                        <td>{{ format.money(seen.bill.fuelFeeMillimes) }}</td>
                      </tr>
                    }
                    @if (seen.bill.levyMillimes) {
                      <tr>
                        <td>{{ t("Prélèvement de l'État", 'State levy') }}</td>
                        <td>{{ format.money(seen.bill.levyMillimes) }}</td>
                      </tr>
                    }
                    <tr>
                      <td>{{ t('TVA', 'VAT') }}</td>
                      <td>{{ format.money(seen.bill.vatMillimes) }}</td>
                    </tr>
                    <tr>
                      <td>{{ t('Timbre de la facture', 'Stamp duty') }}</td>
                      <td>{{ format.money(seen.bill.stampMillimes) }}</td>
                    </tr>
                    <tr class="total">
                      <td>{{ t('Supplément', 'Supplement') }}</td>
                      <td>{{ format.money(seen.bill.totalMillimes ?? 0) }}</td>
                    </tr>
                  </tbody>
                </table>
              }
              @if (d.account.balanceMillimes > 0) {
                <p>
                  {{ t('Déjà dû avant ce retour :', 'Already owed before this return:') }}
                  <strong>{{ format.money(d.account.balanceMillimes) }}</strong>
                </p>
              }
              @if (due(); as amount) {
                <p class="due">
                  {{ t('À encaisser :', 'To collect:') }}
                  <strong>{{ format.money(amount) }}</strong>
                </p>
                <fl-receipt [due]="amount" [partial]="true" />
                <p class="fl-quiet">
                  {{
                    t(
                      'Sans paiement maintenant, la somme reste écrite dans les paiements à recevoir.',
                      'Without a payment now, the amount stays in the payments to receive.'
                    )
                  }}
                </p>
              }
              @if (seen.nextDepartureAt) {
                <p class="fl-notice">
                  {{ t('Prochain départ de cette voiture :', 'Next departure of this car:') }}
                  {{ format.moment(seen.nextDepartureAt) }}.
                </p>
              }
            } @else {
              <div class="fl-loading"></div>
            }
            @if (refusal()) {
              <p class="fl-error" role="alert">{{ refusal() }}</p>
            }
            <button
              matButton="filled"
              [disabled]="
                !preview() || !kmOk() || busy() || (keeping() > 0 && reason().trim().length < 3)
              "
              (click)="close()"
            >
              {{ t('Reprendre la voiture et clore', 'Take the car back and close') }}
            </button>
          </aside>
        </div>
      }
    } @else {
      <div class="fl-loading"></div>
    }
  `,
  styleUrl: './handover.scss',
})
export default class CarReturn {
  private readonly api = inject(Api);
  private readonly say = inject(Say);
  private readonly router = inject(Router);
  private readonly photos = inject(Photos);
  protected readonly i18n = inject(I18n);
  protected readonly t = this.i18n.t;
  protected readonly format = inject(Format);
  protected readonly office = inject(Office);
  readonly id = input.required<string>();

  private readonly url = (path = '') => this.office.api(`reservations/${this.id()}${path}`);
  protected readonly detail = kept(
    httpResource<OfficeReservationDetail>(() => (this.office.slug() ? this.url() : undefined)),
  );
  protected readonly km = linkedSignal(() => this.detail()?.vehicleOdometerKm ?? 0);
  protected readonly fuel = linkedSignal(() => this.detail()?.vehicleFuelEighths ?? 8);
  protected readonly kmOk = computed(() => this.km() >= (this.detail()?.vehicleOdometerKm ?? 0));
  private readonly readings = debounced(
    () => ({ odometerKm: this.km(), fuelEighths: this.fuel() }),
    200,
  );
  protected readonly busy = signal(false);
  protected readonly preview = kept(
    httpResource<ReturnPreview>(() => {
      // A plain address: the same readings are not asked twice, and nothing is asked while the contract closes.
      if (this.busy() || !this.kmOk() || !this.readings.hasValue()) return undefined;
      const { odometerKm, fuelEighths } = this.readings.value();
      const detail = this.detail();
      return detail?.reservation.status === 'InProgress' && odometerKm >= detail.vehicleOdometerKm
        ? this.url(`/return?odometerKm=${odometerKm}&fuelEighths=${fuelEighths}`)
        : undefined;
    }),
  );

  /** The supplement of this return, and what was still owed before. */
  protected readonly due = computed(() =>
    Math.max(
      0,
      (this.preview()?.bill.totalMillimes ?? 0) + (this.detail()?.account.balanceMillimes ?? 0),
    ),
  );
  private readonly receipt = viewChild(Receipt);

  protected readonly marks = signal<MarkInput[]>([]);
  protected readonly keeping = signal(0);
  protected readonly reason = linkedSignal(() =>
    this.marks().length ? this.t('Nouveau dégât au retour', 'New damage at the return') : '',
  );
  protected readonly note = signal('');
  protected readonly refusal = signal('');
  protected readonly upload = (photo: File) => this.photos.send(this.id(), photo);

  constructor() {
    pageTitle(() => this.t('Retour de la voiture', 'Return of the car'));
  }

  protected async close(): Promise<void> {
    this.busy.set(true);
    this.refusal.set('');
    try {
      const result = await this.api.post<ReturnResult>(this.url('/return'), {
        odometerKm: this.km(),
        fuelEighths: this.fuel(),
        newMarks: this.marks(),
        note: this.note().trim(),
        keptMillimes: this.keeping(),
        keptReason: this.reason().trim() || null,
        payment: this.receipt()?.payment() ?? null,
      });
      await this.router.navigate(this.office.page('reservations', this.id()));
      this.say.done(
        [
          this.t('Voiture reprise, contrat clos.', 'Car taken back, contract closed.'),
          result.invoiceNumber ? `${this.t('Facture', 'Invoice')} ${result.invoiceNumber}.` : '',
          `${this.t('Caution à rendre :', 'Deposit to give back:')} ${this.format.money(result.depositBackMillimes)}.`,
          result.leftToPayMillimes > 0
            ? `${this.t('Reste à payer :', 'Left to pay:')} ${this.format.money(result.leftToPayMillimes)}.`
            : '',
        ]
          .filter(Boolean)
          .join(' '),
      );
    } catch (error) {
      this.refusal.set(explain(error, this.i18n));
    } finally {
      this.busy.set(false);
    }
  }
}
