import { httpResource } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  debounced,
  inject,
  linkedSignal,
  signal,
  viewChild,
} from '@angular/core';
import { form, FormRoot } from '@angular/forms/signals';
import { MatButton } from '@angular/material/button';
import { Router } from '@angular/router';
import { Api, kept } from '../../core/api';
import type {
  AgencyProfile,
  CustomerDetail,
  CustomerRow,
  OfficeReservationDetail,
  SearchResult,
} from '../../core/api.types';
import { explain, isCode } from '../../core/errors';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { Labels } from '../../core/labels';
import { pageTitle } from '../../core/page-title';
import { addDays, localDay, localHour, toInstant } from '../../core/zoned';
import { CarPhoto } from '../../ui/car-photo';
import { CustomerFields, customerRules, noCustomer } from '../../ui/customer-fields';
import { MomentField } from '../../ui/moment-field';
import { PriceTable } from '../../ui/price-table';
import { Receipt } from '../../ui/receipt';
import { Office } from '../office';

/** Someone stands at the desk or calls: dates, car, customer, and what they pay today. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CarPhoto, CustomerFields, FormRoot, MatButton, MomentField, PriceTable, Receipt],
  template: `
    <div class="fl-page-head">
      <div>
        <h1>{{ t('Nouvelle réservation', 'New reservation') }}</h1>
        <p>
          {{
            t(
              'Le client est au comptoir ou au téléphone. La réservation est ferme tout de suite.',
              'The customer is at the desk or on the phone. The reservation is firm at once.'
            )
          }}
        </p>
      </div>
    </div>
    <div class="sides">
      <section>
        <h2>1. {{ t('Dates', 'Dates') }}</h2>
        <div class="fl-form">
          <fl-moment-field [label]="t('Départ', 'Departure')" [(value)]="from" />
          <fl-moment-field [label]="t('Retour', 'Return')" [(value)]="to" />
        </div>
        <h2>2. {{ t('Voiture', 'Car') }}</h2>
        @if (failure()) {
          <p class="fl-notice">{{ failure() }}</p>
        } @else {
          <div class="cars" role="radiogroup" [attr.aria-label]="t('Voitures libres', 'Free cars')">
            @for (offer of free(); track offer.id) {
              <button
                type="button"
                role="radio"
                [attr.aria-checked]="offer.id === car()?.id"
                (click)="chosen.set(offer.id)"
              >
                <fl-car-photo
                  [photo]="offer.photoKey"
                  [body]="offer.body"
                  [paint]="offer.paint"
                  sizes="96px"
                />
                <span
                  ><strong>{{ offer.name }}</strong
                  ><br />{{ labels.gearbox(offer.gearbox) }}, {{ labels.fuel(offer.fuel) }}</span
                >
                <b class="fl-num">{{ format.dinars(offer.price.totalMillimes) }}</b>
              </button>
            } @empty {
              <p class="fl-empty">
                {{
                  offers()
                    ? t('Aucune voiture libre à ces dates.', 'No car free for these dates.')
                    : t('Recherche…', 'Searching…')
                }}
              </p>
            }
          </div>
        }
      </section>
      <section>
        <h2>3. {{ t('Client', 'Customer') }}</h2>
        <label class="fl-label">
          {{
            t(
              'Déjà venu ? Cherchez son nom ou son téléphone',
              'Been here before? Search by name or phone'
            )
          }}
          <input class="fl-input" type="search" #find (input)="search.set(find.value)" />
        </label>
        @if (found()?.length && search()) {
          <ul class="fl-lanes tight">
            @for (row of found()!.slice(0, 5); track row.id) {
              <li>
                <button type="button" class="fl-link" (click)="pick(row)">
                  {{ row.fullName }}
                </button>
                <span class="fl-quiet">&nbsp; {{ row.phone }}, {{ row.city }}</span>
              </li>
            }
          </ul>
        }
        @if (known()) {
          <p class="fl-notice known">
            {{ t('Client connu : sa fiche est reprise.', 'Known customer: their record is used.') }}
            <button type="button" class="fl-link" (click)="forget()">
              {{ t('Changer', 'Change') }}
            </button>
          </p>
        }
        <form [formRoot]="entry">
          <fl-customer-fields [of]="entry" [agency]="office.agency.profile()?.name ?? ''" />
          @if (car(); as offer) {
            <h2>4. {{ t('Prix', 'Price') }}</h2>
            <fl-price-table [quote]="offer.price" />
            <h2>5. {{ t('Payé aujourd’hui', 'Paid today') }}</h2>
            <fl-receipt [due]="offer.price.totalMillimes" [partial]="true" />
            <p class="fl-quiet">
              {{
                t(
                  'La moitié, tout ou rien : le reste s’encaisse avec les clés.',
                  'Half, all or nothing: the rest is collected with the keys.'
                )
              }}
            </p>
          }
          @if (refusal()) {
            <p class="fl-error" role="alert">{{ refusal() }}</p>
          }
          <button matButton="filled" type="submit" [disabled]="!car() || entry().submitting()">
            {{ t('Réserver', 'Book') }}
          </button>
        </form>
      </section>
    </div>
  `,
  styles: `
    .sides {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(min(100%, 420px), 1fr));
      gap: 20px clamp(28px, 4vw, 70px);
      align-items: start;
    }
    h2 {
      margin: 6px 0 12px;
      font-size: 21px;
    }
    section > .fl-form {
      row-gap: 14px;
    }
    section h2:not(:first-child) {
      margin-top: 24px;
    }
    .cars {
      max-height: 520px;
      margin: 0;
      padding: 3px;
      overflow-y: auto;
      list-style: none;
    }
    .cars button {
      display: grid;
      grid-template-columns: 96px 1fr auto;
      gap: 14px;
      align-items: center;
      width: 100%;
      padding: 9px 12px;
      border: 0;
      border-bottom: 2px dashed var(--fl-line);
      background: none;
      color: inherit;
      font: inherit;
      text-align: left;
      cursor: pointer;
    }
    .cars button:hover {
      background: var(--fl-white);
    }
    .cars button[aria-checked='true'] {
      border-radius: 12px;
      background: var(--fl-azure-light);
      box-shadow: inset 0 0 0 2.5px var(--fl-petrol);
    }
    .known {
      margin: 12px 0;
    }
    form {
      display: grid;
      gap: 8px;
      margin-top: 18px;
    }
    form > button {
      justify-self: start;
      margin-top: 10px;
    }
  `,
})
export default class DeskBooking {
  private readonly i18n = inject(I18n);
  private readonly api = inject(Api);
  private readonly router = inject(Router);
  protected readonly t = this.i18n.t;
  protected readonly format = inject(Format);
  protected readonly labels = inject(Labels);
  protected readonly office = inject(Office);

  protected readonly from = linkedSignal(() => this.soon(this.office.agency.profile()));
  protected readonly to = linkedSignal(() =>
    toInstant(
      addDays(localDay(this.from(), this.format.zone()), 3),
      localHour(this.from(), this.format.zone()),
      this.format.zone(),
    ),
  );
  protected readonly chosen = signal('');
  private readonly search_ = httpResource<SearchResult>(() =>
    this.office.agency.profile()
      ? {
          url: `/api/agencies/${this.office.slug()}/offers`,
          params: { from: this.from(), to: this.to() },
        }
      : undefined,
  );
  protected readonly offers = kept(this.search_);
  protected readonly failure = computed(() =>
    this.search_.error() ? explain(this.search_.error(), this.i18n) : '',
  );
  protected readonly free = computed(
    () => this.offers()?.offers.filter((offer) => offer.free) ?? [],
  );
  protected readonly car = computed(() => this.free().find((offer) => offer.id === this.chosen()));

  protected readonly search = signal('');
  private readonly asked = debounced(this.search, 250);
  private readonly people = httpResource<CustomerRow[]>(() => {
    const search = this.asked.hasValue() ? this.asked.value().trim() : '';
    return search.length > 1
      ? { url: this.office.api('customers'), params: { search } }
      : undefined;
  });
  protected readonly found = kept(this.people);
  protected readonly known = signal<string | null>(null);
  protected readonly refusal = signal('');
  private readonly receipt = viewChild(Receipt);
  private request = { body: '', key: '' };

  private readonly customer = signal(noCustomer());
  protected readonly entry = form(this.customer, customerRules, {
    submission: { action: () => this.book() },
  });

  constructor() {
    pageTitle(() => this.t('Nouvelle réservation', 'New reservation'));
  }

  /** The next half hour when the agency is open: the customer is waiting. */
  private soon(agency?: AgencyProfile): string {
    const half = 30 * 60_000;
    const next = new Date(Math.ceil((Date.now() + 5 * 60_000) / half) * half);
    if (!agency) return next.toISOString();
    const [day, hour] = [localDay(next, agency.timeZone), localHour(next, agency.timeZone)];
    if (hour < agency.opensAt.slice(0, 5))
      return toInstant(day, agency.opensAt.slice(0, 5), agency.timeZone);
    return hour > agency.closesAt.slice(0, 5)
      ? toInstant(addDays(day, 1), agency.opensAt.slice(0, 5), agency.timeZone)
      : next.toISOString();
  }

  protected async pick(row: CustomerRow): Promise<void> {
    const { customer } = await this.api.get<CustomerDetail>(this.office.api(`customers/${row.id}`));
    this.customer.set({
      ...customer,
      birthDate: customer.birthDate ?? '',
      licenseNumber: customer.licenseNumber ?? '',
      licenseIssuedOn: customer.licenseIssuedOn ?? '',
    });
    this.known.set(row.id);
    this.search.set('');
  }

  protected forget(): void {
    this.known.set(null);
    this.customer.set(noCustomer());
  }

  private async book(): Promise<void> {
    this.refusal.set('');
    const {
      fullName,
      email,
      phone,
      address,
      city,
      birthDate,
      licenseNumber,
      licenseIssuedOn,
      acceptsWhatsapp,
    } = this.customer();
    const body = {
      vehicleId: this.car()!.id,
      from: this.from(),
      to: this.to(),
      locale: this.i18n.lang(),
      customerId: this.known(),
      customer: {
        fullName,
        email,
        phone,
        address,
        city,
        birthDate,
        licenseNumber,
        licenseIssuedOn,
        acceptsWhatsapp,
      },
      payment: this.receipt()?.payment() ?? null,
    };
    const text = JSON.stringify(body);
    if (this.request.body !== text) this.request = { body: text, key: crypto.randomUUID() };
    try {
      const { reservation } = await this.api.post<OfficeReservationDetail>(
        this.office.api('reservations'),
        body,
        { 'Idempotency-Key': this.request.key },
      );
      await this.router.navigate(this.office.page('reservations', reservation.id));
    } catch (error) {
      this.refusal.set(explain(error, this.i18n));
      if (isCode(error, 'VEHICLE_TAKEN')) this.search_.reload();
    }
  }
}
