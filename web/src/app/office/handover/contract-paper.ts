import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import type { MarkInput, OfficeReservationDetail, SignatureInput } from '../../core/api.types';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { Labels } from '../../core/labels';
import { Logo } from '../../ui/logo';
import { Office } from '../office';

/** The contract as it will be printed. What the employee fills in on the right appears here at once. */
@Component({
  selector: 'fl-contract-paper',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Logo],
  template: `
    @let d = detail();
    @let r = d.reservation;
    <header>
      <div>
        <b><fl-logo /> {{ agency()?.name }}</b>
        <p>
          {{ agency()?.legalName }}<br />{{ agency()?.address }}, {{ agency()?.city }}<br />{{
            t('Matricule fiscal', 'Tax number')
          }}
          {{ agency()?.taxId }}
        </p>
      </div>
      <p>
        {{ t('Réservation', 'Reservation') }}<br /><strong>{{ r.code }}</strong
        ><br />{{
          t(
            'Le numéro du contrat est donné à la signature.',
            'The contract number is given at the signature.'
          )
        }}
      </p>
    </header>
    <h2>{{ t('Contrat de location', 'Rental contract') }}</h2>
    <div class="two">
      <section>
        <h3>{{ t('Locataire', 'Customer') }}</h3>
        <p>
          {{ d.customer.fullName }}<br />{{ d.customer.address }}, {{ d.customer.city }}<br />{{
            d.customer.phone
          }}<br />{{ d.customer.email }}
          @if (form()?.localAddress; as stay) {
            <br />{{ t('Pendant le séjour', 'During the stay') }}{{ t(' :', ':') }} {{ stay }}
          }
        </p>
        <h3>{{ t('Conducteurs autorisés', 'Authorized drivers') }}</h3>
        @for (driver of d.drivers; track driver.id) {
          <p>
            {{ driver.fullName }}, {{ t('permis', 'licence') }} {{ driver.licenseNumber }}<br />
            @if (driver.document; as document) {
              {{ labels.identity(document.kind) }} {{ document.number }}
            } @else {
              <mark class="gap">{{
                t('Pièce d’identité à noter', 'Identity document to fill in')
              }}</mark>
            }
          </p>
        }
      </section>
      <section>
        <h3>{{ t('Voiture', 'Car') }}</h3>
        <p>
          {{ r.vehicleName }}, {{ r.plate }}<br />
          {{ t('Compteur', 'Odometer') }} <mark>{{ format.km(odometerKm()) }}</mark><br />
          {{ t('Carburant', 'Fuel') }} <mark>{{ format.fuel(fuelEighths()) }}</mark>
        </p>
        <h3>{{ t('Durée et lieux', 'Period and places') }}</h3>
        <p>
          {{ format.moment(r.startsAt) }}, {{ form()?.pickupPlace }}<br />{{
            format.moment(r.endsAt)
          }}, {{ form()?.returnPlace }}
        </p>
      </section>
    </div>
    <h3>{{ t('Prix', 'Price') }}</h3>
    <p>
      {{ format.money(d.quote.totalMillimes) }}
      {{ t('toutes taxes comprises. Reçu', 'all taxes included. Received') }}
      {{ format.money(receivedMillimes()) }}. {{ t('Caution', 'Deposit') }}
      {{ format.money(d.depositMillimes)
      }}{{ form() ? ', ' + labels.depositMethod(form()!.depositMethod).toLowerCase() : '' }}
      @if (d.depositMillimes) {
        <mark>({{ depositTaken() ? t('déposée', 'given') : t('à déposer', 'to be given') }})</mark>
      }
    </p>
    @if (form()?.equipment?.length) {
      <h3>{{ t('Remis avec la voiture', 'Handed over with the car') }}</h3>
      <p>{{ equipment() }}.</p>
    }
    <h3>{{ t('État au départ', 'Condition at departure') }}</h3>
    <p>{{ condition() }}</p>
    @if (form()?.specialTerms; as special) {
      <h3>{{ t('Conditions particulières', 'Special terms') }}</h3>
      <p class="special">{{ special }}</p>
    }
    <h3>{{ t('Conditions générales', 'General terms') }}</h3>
    <div
      class="terms"
      tabindex="0"
      role="region"
      [attr.aria-label]="t('Conditions du contrat', 'Terms of the contract')"
    >
      {{ d.terms }}
    </div>
    <div class="signs">
      <div>{{ t("Pour l'agence", 'For the agency') }}</div>
      <div>
        {{ t('Le client', 'The customer') }}
        @if (signature(); as signed) {
          @if (signed.pngBase64) {
            <img
              [src]="'data:image/png;base64,' + signed.pngBase64"
              [alt]="t('Signature du client', 'Signature of the customer')"
            />
          } @else {
            <p>{{ t('Signé sur papier', 'Signed on paper') }}</p>
          }
        }
      </div>
    </div>
  `,
  styles: `
    :host {
      display: block;
      padding: clamp(20px, 2.8vw, 42px);
      background: var(--fl-white);
      box-shadow:
        0 0 0 1px var(--fl-line),
        0 18px 50px rgb(11 59 70 / 0.1);
      font-size: 15px;
    }
    header {
      display: flex;
      flex-wrap: wrap;
      gap: 12px 24px;
      justify-content: space-between;
      margin-bottom: 18px;
      padding-bottom: 14px;
      border-bottom: 3px solid var(--fl-petrol);
    }
    header b {
      font: 800 22px/1.2 var(--fl-display);
      font-stretch: 112%;
    }
    fl-logo {
      width: 24px;
    }
    h2 {
      margin-bottom: 12px;
      font-size: clamp(21px, 2vw, 28px);
    }
    h3 {
      margin: 16px 0 3px;
      font: 680 16px/1.3 var(--fl-text);
    }
    .two {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(210px, 1fr));
      gap: 14px 30px;
    }
    .two h3:first-child {
      margin-top: 0;
    }
    mark {
      padding: 0 5px;
      border-radius: 4px;
      background: var(--fl-azure-light);
      color: inherit;
      font-weight: 620;
    }
    .gap {
      background: #ffe3d3;
    }
    .special {
      white-space: pre-line;
    }
    .terms {
      max-height: 190px;
      padding: 10px 12px;
      overflow-y: auto;
      background: var(--fl-limewash);
      font-size: 13.5px;
      white-space: pre-line;
    }
    .signs {
      display: grid;
      grid-template-columns: 1fr 1fr;
      gap: 30px;
      margin-top: 26px;
    }
    .signs div {
      min-height: 100px;
      padding-top: 7px;
      border-top: 1.5px solid var(--fl-petrol);
    }
    img {
      display: block;
      max-width: 100%;
      height: 66px;
      object-fit: contain;
    }
  `,
})
export class ContractPaper {
  protected readonly t = inject(I18n).t;
  protected readonly format = inject(Format);
  protected readonly labels = inject(Labels);
  protected readonly agency = inject(Office).agency.profile;
  readonly detail = input.required<OfficeReservationDetail>();
  readonly odometerKm = input.required<number>();
  readonly fuelEighths = input.required<number>();
  readonly marks = input.required<MarkInput[]>();
  readonly depositTaken = input.required<boolean>();
  readonly receivedMillimes = input.required<number>();
  readonly signature = input<SignatureInput | null>(null);

  protected readonly form = computed(() => this.detail().contract?.form);
  protected readonly equipment = computed(() =>
    this.form()!
      .equipment.map((item) => this.labels.equipment(item))
      .join(', '),
  );

  protected readonly condition = computed(() => {
    const marks = [...this.detail().openMarks, ...this.marks()];
    return marks.length
      ? `${marks.map((mark) => `${this.labels.damage(mark.kind)}, ${this.labels.zone(mark.zone).toLowerCase()}`).join(' ; ')}.`
      : this.t('Aucun dégât.', 'No damage.');
  });
}
