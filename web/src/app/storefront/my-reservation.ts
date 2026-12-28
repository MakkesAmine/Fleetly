import { httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { Api, kept } from '../core/api';
import type { CustomerReservationDetail } from '../core/api.types';
import { Format } from '../core/format';
import { I18n } from '../core/i18n';
import { Labels } from '../core/labels';
import { pageTitle } from '../core/page-title';
import { Ask } from '../ui/ask';
import { BankLines } from '../ui/bank-lines';
import { CarPhoto } from '../ui/car-photo';
import { Documents } from '../ui/documents';
import { Plate } from '../ui/plate';
import { PriceTable } from '../ui/price-table';
import { Say } from '../ui/say';
import { Agency } from './agency';
import { AgencyHeader } from './agency-header';

/** One reservation seen by its customer: what happens next, the price, the papers. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [AgencyHeader, BankLines, CarPhoto, Documents, MatButton, Plate, PriceTable, RouterLink],
  template: `
    <fl-agency-header />
    <main>
      @if (detail(); as d) {
        @let r = d.reservation;
        <header>
          <div>
            <p class="fl-state" [attr.data-state]="r.status" aria-live="polite">
              {{ labels.status(r.status) }}
            </p>
            <h1>{{ headline() }}</h1>
            <p class="fl-quiet">{{ t('Réservation', 'Reservation') }} {{ r.code }}</p>
          </div>
          <fl-car-photo
            [photo]="r.car.photoKey"
            [body]="r.car.body"
            [paint]="r.car.paint"
            sizes="(max-width: 620px) 90vw, 340px"
            eager
          />
        </header>
        @if (r.status === 'PendingPayment') {
          <section class="fl-sheet pay" [attr.aria-label]="t('Paiement', 'Payment')">
            <div>
              <p class="sum">{{ format.money(missing()) }}</p>
              <p>
                {{ t('à payer avant', 'to pay before') }}
                <strong>{{ format.moment(r.expiresAt!) }}</strong>.
                {{
                  t(
                    'Ensuite, la voiture sera proposée à d’autres.',
                    'After that, the car is offered to others.'
                  )
                }}
              </p>
              @if (rest(); as left) {
                <p class="fl-quiet">
                  {{ t('Puis', 'Then') }} {{ format.money(left) }}
                  {{ t('au départ.', 'at pick-up.') }}
                </p>
              }
            </div>
            @if (d.payment.way === 'Transfer' && d.payment.bank) {
              <div class="fl-stack">
                <h2>{{ t('Faites un virement', 'Make a bank transfer') }}</h2>
                <fl-bank-lines [bank]="d.payment.bank" />
                <p>
                  {{ t('Motif du virement :', 'Reason for the transfer:') }}
                  <strong>{{ r.code }}</strong>
                </p>
                @if (d.payment.transferDeclaredAt; as at) {
                  <p class="fl-notice" role="status">
                    {{ t('Virement annoncé le', 'Transfer announced on') }} {{ format.moment(at) }},
                    {{ t('référence', 'reference') }} {{ d.payment.transferReference }}.
                    {{
                      t(
                        'L’agence confirme dès qu’il arrive sur son compte.',
                        'The agency confirms as soon as it reaches its account.'
                      )
                    }}
                  </p>
                } @else {
                  <form class="fl-row" (submit)="declare($event)">
                    <label class="fl-label">
                      {{
                        t(
                          'Virement fait ? Donnez sa référence',
                          'Transfer made? Give its reference'
                        )
                      }}
                      <input
                        #words
                        class="fl-input"
                        type="text"
                        required
                        minlength="2"
                        maxlength="60"
                        [value]="reference()"
                        (input)="reference.set(words.value)"
                      />
                    </label>
                    <button matButton="filled" type="submit" [disabled]="busy()">
                      {{ t('Prévenir l’agence', 'Tell the agency') }}
                    </button>
                  </form>
                }
              </div>
            } @else {
              <div class="fl-stack">
                <h2>{{ t('Payez à l’agence', 'Pay at the agency') }}</h2>
                <p>
                  {{ agency.profile()?.address }}, {{ agency.profile()?.city }}.
                  {{ t('Ouvert de', 'Open from') }} {{ agency.profile()?.opensAt?.slice(0, 5) }}
                  {{ t('à', 'to') }} {{ agency.profile()?.closesAt?.slice(0, 5) }},
                  {{ agency.profile()?.phone }}.
                </p>
                <p class="fl-quiet">
                  {{
                    t(
                      'En espèces, par carte ou par chèque. Donnez le numéro de votre réservation :',
                      'In cash, by card or by cheque. Give the number of your reservation:'
                    )
                  }}
                  <strong>{{ r.code }}</strong>
                </p>
              </div>
            }
          </section>
        }
        <div class="sides">
          <section class="fl-stack">
            <dl class="fl-facts">
              <dt>{{ t('Voiture', 'Car') }}</dt>
              <dd>
                {{ r.car.name }}
                @if (r.car.plate) {
                  <fl-plate [plate]="r.car.plate" />
                }
              </dd>
              <dt>{{ t('Départ', 'Pick-up') }}</dt>
              <dd>{{ format.moment(r.startsAt) }}</dd>
              <dt>{{ t('Retour', 'Return') }}</dt>
              <dd>{{ format.moment(r.endsAt) }}</dd>
              <dt>{{ t('Où', 'Where') }}</dt>
              <dd>{{ agency.profile()?.address }}, {{ agency.profile()?.city }}</dd>
              @if (depositWords(); as words) {
                <dt>{{ t('Caution', 'Deposit') }}</dt>
                <dd>{{ words }}</dd>
              }
            </dl>
            @if (r.status === 'Confirmed') {
              <p>
                {{
                  t(
                    'Venez avec votre permis et votre pièce d’identité. Vous signez le contrat sur place, après le tour de la voiture.',
                    'Bring your licence and your identity document. You sign the contract there, after walking around the car.'
                  )
                }}
                <a
                  class="fl-link"
                  [href]="
                    '/api/agencies/' + agency.slug() + '/me/reservations/' + r.id + '/contract'
                  "
                  target="_blank"
                  rel="noopener"
                  >{{ t('Lire le contrat', 'Read the contract') }}</a
                >
              </p>
            }
            <h2>{{ t('Documents', 'Documents') }}</h2>
            <fl-documents
              [documents]="d.documents"
              [base]="'/api/agencies/' + agency.slug() + '/me/files/'"
            />
            @if (d.messages.length) {
              <h2>{{ t('Messages', 'Messages') }}</h2>
              <ul class="fl-lanes tight">
                @for (message of d.messages; track message.at) {
                  <li>
                    {{ labels.message(message.kind) }}
                    <span class="fl-quiet">{{ format.moment(message.at) }}</span>
                  </li>
                }
              </ul>
            }
          </section>
          <aside class="fl-sheet fl-stack">
            <fl-price-table
              [quote]="d.quote"
              [total]="t('Prix de la location', 'Price of the rental')"
            />
            @for (payment of d.payments; track payment.at) {
              <p class="fl-quiet">
                {{ payment.direction === 'In' ? t('Payé', 'Paid') : t('Rendu', 'Given back')
                }}{{ t(' :', ':') }} {{ format.money(payment.amountMillimes) }},
                {{ labels.method(payment.method).toLowerCase() }}, {{ format.moment(payment.at) }}
              </p>
            }
            @if (r.status !== 'PendingPayment' && d.payment.account.balanceMillimes) {
              <p class="balance">
                @if (d.payment.account.balanceMillimes > 0) {
                  {{ t('Reste à payer', 'Left to pay') }}
                  <strong>{{ format.money(d.payment.account.balanceMillimes) }}</strong>
                } @else {
                  {{ t('À vous rendre', 'To give back to you') }}
                  <strong>{{ format.money(-d.payment.account.balanceMillimes) }}</strong>
                }
              </p>
            }
            @if (d.refundIfCancelledMillimes !== null) {
              <button matButton="outlined" (click)="cancel(d)">
                {{ t('Annuler la réservation', 'Cancel the reservation') }}
              </button>
            }
          </aside>
        </div>
      } @else if (resource.error()) {
        <h1>{{ t('Réservation introuvable', 'Reservation not found') }}</h1>
        <p>
          <a class="fl-link" [routerLink]="['/a', agency.slug(), 'me']">{{
            t('Mes réservations', 'My reservations')
          }}</a>
        </p>
      } @else {
        <div class="fl-loading"></div>
      }
    </main>
  `,
  styles: `
    main {
      display: grid;
      gap: 28px;
      padding: 18px clamp(18px, 4vw, 56px) 72px;
    }
    header {
      display: flex;
      flex-wrap: wrap;
      gap: 20px;
      justify-content: space-between;
      align-items: flex-end;
    }
    h1 {
      margin: 8px 0 6px;
      font-size: clamp(32px, 4.6vw, 62px);
    }
    h2 {
      margin-top: 14px;
      font-size: 22px;
    }
    fl-car-photo {
      width: min(340px, 100%);
    }
    .sides {
      display: grid;
      grid-template-columns: minmax(0, 1.3fr) minmax(300px, 1fr);
      gap: clamp(28px, 5vw, 80px);
      align-items: start;
    }
    aside button {
      justify-self: start;
    }
    .balance {
      display: flex;
      justify-content: space-between;
      padding-top: 11px;
      border-top: 3px dashed var(--fl-line);
      font-size: 18px;
    }
    .pay {
      display: grid;
      grid-template-columns: minmax(0, 1fr) minmax(0, 1.5fr);
      gap: 24px clamp(26px, 5vw, 70px);
    }
    .pay h2 {
      margin: 0;
    }
    .sum {
      font: 780 clamp(34px, 4.4vw, 56px) / 1 var(--fl-display);
      font-stretch: 84%;
      margin-bottom: 10px;
    }
    form {
      align-items: flex-end;
    }
    form label {
      flex: 1 1 240px;
    }
    @media (max-width: 900px) {
      .sides,
      .pay {
        grid-template-columns: minmax(0, 1fr);
      }
    }
  `,
})
export default class MyReservation {
  private readonly i18n = inject(I18n);
  private readonly api = inject(Api);
  private readonly ask = inject(Ask);
  private readonly say = inject(Say);
  protected readonly t = this.i18n.t;
  protected readonly format = inject(Format);
  protected readonly labels = inject(Labels);
  protected readonly agency = inject(Agency);
  readonly id = input.required<string>();

  private readonly url = computed(
    () => `/api/agencies/${this.agency.slug()}/me/reservations/${this.id()}`,
  );
  protected readonly resource = httpResource<CustomerReservationDetail>(() =>
    this.agency.slug() ? this.url() : undefined,
  );
  protected readonly detail = kept(this.resource);
  protected readonly reference = signal('');
  protected readonly busy = signal(false);

  /** What the customer pays now, and what stays for the day of the departure. */
  protected readonly missing = computed(() => {
    const { advanceMillimes, account } = this.detail()!.payment;
    return Math.max(0, advanceMillimes - account.receivedMillimes);
  });
  protected readonly rest = computed(
    () => this.detail()!.quote.totalMillimes - this.detail()!.payment.advanceMillimes,
  );
  protected readonly headline = computed(() => {
    const { status, startsAt, endsAt } = this.detail()!.reservation;
    switch (status) {
      case 'PendingPayment':
        return this.t('La voiture est gardée pour vous', 'The car is kept for you');
      case 'Confirmed':
        return `${this.t('Départ', 'Pick-up')} ${this.format.longDay(startsAt)}`;
      case 'InProgress':
        return `${this.t('Retour', 'Return')} ${this.format.longDay(endsAt)}`;
      case 'Completed':
        return this.t('Voyage terminé', 'Trip completed');
      case 'Expired':
        return this.t('Le délai de paiement est passé', 'The time to pay has passed');
      case 'Cancelled':
        return this.t('Réservation annulée', 'Reservation cancelled');
    }
  });

  constructor() {
    pageTitle(
      () => `${this.t('Réservation', 'Reservation')} ${this.detail()?.reservation.code ?? ''}`,
    );
  }

  protected depositWords(): string {
    const { deposit, depositMillimes, reservation } = this.detail()!;
    if (!deposit && !['PendingPayment', 'Confirmed'].includes(reservation.status)) return '';
    const amount = this.format.dinars(depositMillimes);
    if (!deposit) return `${amount}, ${this.t('à déposer au départ', 'given at pick-up')}`;
    if (deposit.status === 'Held')
      return `${amount}, ${this.t('déposée à l’agence', 'held by the agency')}`;
    if (deposit.status === 'Released') return `${amount}, ${this.t('rendue', 'given back')}`;
    return `${this.format.money(deposit.keptMillimes)} ${this.t('gardés :', 'kept:')} ${deposit.reason ?? ''}`;
  }

  protected async declare(event: Event): Promise<void> {
    event.preventDefault();
    this.busy.set(true);
    await this.say.after(
      this.api.post(`${this.url()}/transfer`, { reference: this.reference().trim() }),
      this.t('L’agence est prévenue.', 'The agency is told.'),
    );
    this.busy.set(false);
    this.resource.reload();
  }

  protected async cancel(detail: CustomerReservationDetail): Promise<void> {
    const refund = detail.refundIfCancelledMillimes!;
    const agreed = await this.ask.confirm({
      title: this.t('Annuler la réservation ?', 'Cancel the reservation?'),
      text: refund
        ? `${this.t('L’agence vous rendra', 'The agency will give you back')} ${this.format.money(refund)}. ${this.t('La voiture sera proposée à un autre client.', 'The car will be offered to another customer.')}`
        : detail.payment.account.receivedMillimes
          ? this.t(
              'Il est trop tard pour une annulation gratuite : l’agence garde ce que vous avez payé, comme écrit dans ses conditions.',
              'It is too late to cancel for free: the agency keeps what you paid, as written in its terms.',
            )
          : this.t(
              'Vous n’avez rien payé, vous ne devez rien. La voiture sera proposée à un autre client.',
              'You paid nothing and owe nothing. The car will be offered to another customer.',
            ),
      yes: this.t('Annuler la réservation', 'Cancel the reservation'),
      serious: true,
    });
    if (
      agreed &&
      (await this.say.after(
        this.api.post(`${this.url()}/cancellation`),
        this.t('Réservation annulée.', 'Reservation cancelled.'),
      ))
    )
      this.resource.reload();
  }
}
