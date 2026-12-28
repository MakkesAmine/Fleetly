import { httpResource } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  input,
  linkedSignal,
  signal,
  viewChild,
} from '@angular/core';
import { MatButton } from '@angular/material/button';
import { Router, RouterLink } from '@angular/router';
import { Api, kept } from '../../core/api';
import type { MarkInput, OfficeReservationDetail, SignatureInput } from '../../core/api.types';
import { explain } from '../../core/errors';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { Labels } from '../../core/labels';
import { pageTitle } from '../../core/page-title';
import { CarPlan } from '../../ui/car-plan';
import { FuelGauge } from '../../ui/fuel-gauge';
import { Receipt } from '../../ui/receipt';
import { Say } from '../../ui/say';
import { SignaturePad } from '../../ui/signature-pad';
import { Office } from '../office';
import { ContractPaper } from './contract-paper';
import { Photos } from './photos';

/** The keys are handed over: the contract fills itself on the left, the customer signs on the right. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CarPlan, ContractPaper, FuelGauge, MatButton, Receipt, RouterLink, SignaturePad],
  providers: [Photos],
  template: `
    @if (detail(); as d) {
      @let r = d.reservation;
      <div class="fl-page-head">
        <div>
          <h1>{{ t('Remise des clés', 'Handing over the keys') }}</h1>
          <p>{{ r.customerName }}, {{ r.vehicleName }}, {{ format.moment(r.startsAt) }}</p>
        </div>
        <a class="fl-link" [routerLink]="office.page('reservations', r.id)">{{
          t('Revenir à la réservation', 'Back to the reservation')
        }}</a>
      </div>
      @if (r.status !== 'Confirmed') {
        <p class="fl-notice">
          {{
            t(
              'Cette réservation n’attend pas de départ.',
              'This reservation is not waiting for a departure.'
            )
          }}
        </p>
      } @else {
        @if (early()) {
          <p class="fl-notice">
            {{
              t(
                'Trop tôt : la voiture se remet au plus deux heures avant le départ prévu. Vous pouvez déjà tout préparer.',
                'Too early: the car is handed over two hours before the planned departure at most. You can already prepare everything.'
              )
            }}
          </p>
        }
        <div class="sides">
          <fl-contract-paper
            [detail]="d"
            [odometerKm]="km()"
            [fuelEighths]="fuel()"
            [marks]="marks()"
            [depositTaken]="deposit()"
            [receivedMillimes]="d.account.receivedMillimes + (payment()?.amountMillimes ?? 0)"
            [signature]="signature()"
          />
          <ol class="steps">
            <li [class.ok]="contractOk()">
              <h2>{{ t('Contrat', 'Contract') }}</h2>
              @if (contractOk()) {
                <p>
                  {{
                    d.contract?.filled
                      ? t(
                          'Rempli : pièces d’identité, lieux et équipement sont notés.',
                          'Filled in: identity documents, places and equipment are written.'
                        )
                      : t(
                          'Pièces d’identité notées. Les lieux et l’équipement sont ceux de l’agence : vérifiez-les avec le client.',
                          'Identity documents written. The places and the equipment are the usual ones: check them with the customer.'
                        )
                  }}
                </p>
              } @else {
                <p class="fl-error">
                  {{
                    t(
                      'Il manque la pièce d’identité d’un conducteur.',
                      'The identity document of a driver is missing.'
                    )
                  }}
                </p>
              }
              <a class="fl-link" [routerLink]="office.page('reservations', r.id, 'contract')">{{
                contractOk()
                  ? t('Revoir le contrat', 'Review the contract')
                  : t('Remplir le contrat', 'Fill in the contract')
              }}</a>
            </li>
            <li [class.ok]="papersOk()">
              <h2>{{ t('Papiers de la voiture', 'Papers of the car') }}</h2>
              @if (papersOk()) {
                <p>
                  {{
                    t(
                      'Tous valables après le retour, jusqu’au',
                      'All valid after the return, until'
                    )
                  }}
                  {{ format.shortDay(d.papersValidUntil!) }}.
                </p>
              } @else {
                <p class="fl-error">
                  {{
                    t(
                      'Un papier manque ou expire avant le retour. Mettez-le à jour ou changez de voiture.',
                      'A paper is missing or expires before the return. Update it or change the car.'
                    )
                  }}
                </p>
                <a class="fl-link" [routerLink]="office.page('fleet', r.vehicleId)">{{
                  t('Voir les papiers', 'See the papers')
                }}</a>
              }
            </li>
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
                    {{ t('Le dernier relevé est', 'The last reading is') }}
                    {{ format.km(d.vehicleOdometerKm) }}.
                  </p>
                }
                <fl-fuel-gauge [(eighths)]="fuel" />
              </div>
            </li>
            <li class="ok">
              <h2>{{ t('État de la voiture', 'Condition of the car') }}</h2>
              <fl-car-plan
                [paint]="r.paint"
                [known]="d.openMarks"
                [(marks)]="marks"
                [upload]="upload"
              />
              <label class="fl-label">
                {{ t('Remarque', 'Note') }}
                <textarea
                  class="fl-input"
                  maxlength="1000"
                  #words
                  (input)="note.set(words.value)"
                ></textarea>
              </label>
            </li>
            <li [class.ok]="paid()">
              <h2>{{ t('Reste du prix', 'Rest of the price') }}</h2>
              @if (d.account.balanceMillimes > 0) {
                <p class="due">
                  {{ format.money(d.account.balanceMillimes) }}
                  {{
                    t(
                      'à encaisser avant de remettre les clés.',
                      'to collect before the keys are handed over.'
                    )
                  }}
                </p>
                <fl-receipt [due]="d.account.balanceMillimes" />
              } @else {
                <p>{{ t('Tout est payé.', 'Everything is paid.') }}</p>
              }
            </li>
            @if (d.depositMillimes) {
              <li [class.ok]="deposit()">
                <h2>{{ t('Caution', 'Deposit') }}</h2>
                <label class="fl-check">
                  <input type="checkbox" [checked]="deposit()" (change)="deposit.set(!deposit())" />
                  <span>
                    {{ t('J’ai reçu la caution de', 'I received the deposit of') }}
                    {{ format.dinars(d.depositMillimes)
                    }}{{
                      d.contract
                        ? ', ' + labels.depositMethod(d.contract.form.depositMethod).toLowerCase()
                        : ''
                    }}. {{ t('Elle est rendue au retour.', 'It is given back at the return.') }}
                  </span>
                </label>
              </li>
            }
            <li [class.ok]="!!signature()">
              <h2>{{ t('Signature du client', 'Signature of the customer') }}</h2>
              <fl-signature-pad [(signature)]="signature" />
              @if (refusal()) {
                <p class="fl-error" role="alert">{{ refusal() }}</p>
              }
              <p class="missing" aria-live="polite">{{ missing() }}</p>
              <button matButton="filled" [disabled]="!!missing() || busy()" (click)="sign()">
                {{ t('Signer et remettre les clés', 'Sign and hand over the keys') }}
              </button>
            </li>
          </ol>
        </div>
      }
    } @else {
      <div class="fl-loading"></div>
    }
  `,
  styleUrl: './handover.scss',
})
export default class Departure {
  private readonly i18n = inject(I18n);
  private readonly api = inject(Api);
  private readonly say = inject(Say);
  private readonly router = inject(Router);
  private readonly photos = inject(Photos);
  protected readonly t = this.i18n.t;
  protected readonly format = inject(Format);
  protected readonly labels = inject(Labels);
  protected readonly office = inject(Office);
  readonly id = input.required<string>();

  protected readonly detail = kept(
    httpResource<OfficeReservationDetail>(() =>
      this.office.slug() ? this.office.api(`reservations/${this.id()}`) : undefined,
    ),
  );
  protected readonly km = linkedSignal(() => this.detail()?.vehicleOdometerKm ?? 0);
  protected readonly fuel = linkedSignal(() => this.detail()?.vehicleFuelEighths ?? 8);
  protected readonly marks = signal<MarkInput[]>([]);
  protected readonly note = signal('');
  protected readonly deposit = signal(false);
  protected readonly signature = signal<SignatureInput | null>(null);
  protected readonly busy = signal(false);
  protected readonly refusal = signal('');

  protected readonly papersOk = computed(() => {
    const [until, end] = [this.detail()?.papersValidUntil, this.detail()?.reservation.endsAt];
    return !!until && !!end && until >= end.slice(0, 10);
  });
  protected readonly early = computed(
    () => Date.parse(this.detail()!.reservation.startsAt) - Date.now() > 2 * 3_600_000,
  );
  protected readonly kmOk = computed(() => this.km() >= (this.detail()?.vehicleOdometerKm ?? 0));
  protected readonly contractOk = computed(() =>
    this.detail()!.drivers.every((driver) => driver.document),
  );
  private readonly receipt = viewChild(Receipt);
  protected readonly payment = computed(() => this.receipt()?.payment() ?? null);
  protected readonly paid = computed(
    () => (this.detail()?.account.balanceMillimes ?? 0) <= 0 || !!this.payment(),
  );
  protected readonly missing = computed(() => {
    if (!this.contractOk())
      return this.t('Il manque : le contrat rempli.', 'Missing: the contract filled in.');
    if (!this.papersOk())
      return this.t('Il manque : des papiers valables.', 'Missing: valid papers.');
    if (!this.kmOk())
      return this.t('Il manque : un kilométrage correct.', 'Missing: a correct odometer.');
    if (!this.paid())
      return this.t('Il manque : le reste du prix.', 'Missing: the rest of the price.');
    if (this.detail()?.depositMillimes && !this.deposit())
      return this.t('Il manque : la caution.', 'Missing: the deposit.');
    return this.signature()
      ? ''
      : this.t('Il manque : la signature du client.', 'Missing: the signature of the customer.');
  });
  protected readonly upload = (photo: File) => this.photos.send(this.id(), photo);

  constructor() {
    pageTitle(() => this.t('Remise des clés', 'Handing over the keys'));
  }

  protected async sign(): Promise<void> {
    this.busy.set(true);
    this.refusal.set('');
    try {
      const { contract } = await this.api.post<OfficeReservationDetail>(
        this.office.api(`reservations/${this.id()}/departure`),
        {
          odometerKm: this.km(),
          fuelEighths: this.fuel(),
          newMarks: this.marks(),
          note: this.note().trim(),
          depositTaken: this.deposit(),
          payment: this.payment(),
          signature: this.signature(),
        },
      );
      await this.router.navigate(this.office.page('reservations', this.id()));
      this.say.done(
        `${this.t('Contrat', 'Contract')} ${contract?.number} ${this.t('signé. Bonne route !', 'signed. Safe travels!')}`,
      );
    } catch (error) {
      this.refusal.set(explain(error, this.i18n));
    } finally {
      this.busy.set(false);
    }
  }
}
