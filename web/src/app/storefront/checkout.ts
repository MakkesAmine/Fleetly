import { httpResource } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  linkedSignal,
  signal,
} from '@angular/core';
import { form, FormRoot } from '@angular/forms/signals';
import { MatButton } from '@angular/material/button';
import { Router, RouterLink } from '@angular/router';
import { CodeForm } from '../account/code-form';
import { RegisterForm } from '../account/register-form';
import { SignInForm } from '../account/sign-in-form';
import { Api } from '../core/api';
import type {
  BookingCreated,
  CustomerInput,
  CustomerProfile,
  PaymentPlan,
  PaymentWay,
  SearchResult,
} from '../core/api.types';
import { explain, isCode } from '../core/errors';
import { Format } from '../core/format';
import { I18n } from '../core/i18n';
import { Labels } from '../core/labels';
import { pageTitle } from '../core/page-title';
import { Session } from '../core/session';
import { toInstant } from '../core/zoned';
import { CarPhoto } from '../ui/car-photo';
import { CustomerFields, customerRules, noCustomer } from '../ui/customer-fields';
import { PriceTable } from '../ui/price-table';
import { Agency } from './agency';
import { AgencyHeader } from './agency-header';

/** From the chosen car to the request: who drives, how it is paid, then the car is kept while the money arrives. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    AgencyHeader,
    CarPhoto,
    CodeForm,
    CustomerFields,
    FormRoot,
    MatButton,
    PriceTable,
    RegisterForm,
    RouterLink,
    SignInForm,
  ],
  templateUrl: './checkout.html',
  styleUrl: './checkout.scss',
})
export default class Checkout {
  private readonly i18n = inject(I18n);
  private readonly api = inject(Api);
  private readonly router = inject(Router);
  protected readonly t = this.i18n.t;
  protected readonly format = inject(Format);
  protected readonly labels = inject(Labels);
  protected readonly session = inject(Session);
  protected readonly agency = inject(Agency);

  readonly vehicle = input.required<string>();
  readonly from = input('');
  readonly to = input('');

  protected readonly period = computed(() => {
    const zone = this.agency.profile()?.timeZone;
    const moment = /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}$/;
    if (!zone || !moment.test(this.from()) || !moment.test(this.to())) return undefined;
    const instant = (value: string) => toInstant(value.slice(0, 10), value.slice(11), zone);
    return { from: instant(this.from()), to: instant(this.to()) };
  });
  protected readonly search = httpResource<SearchResult>(() =>
    this.period()
      ? { url: `/api/agencies/${this.agency.slug()}/offers`, params: this.period()! }
      : undefined,
  );
  protected readonly offer = computed(() =>
    this.search.hasValue()
      ? this.search.value().offers.find((offer) => offer.id === this.vehicle())
      : undefined,
  );
  protected readonly gone = computed(
    () =>
      // A link without readable dates leads back to the choice, like a car already taken.
      (!!this.agency.profile() && !this.period()) ||
      !!this.search.error() ||
      (this.search.hasValue() && !this.offer()?.free && !this.booking()),
  );

  protected readonly newcomer = signal(true);
  protected readonly booking = signal(false);
  protected readonly failure = signal('');
  protected readonly agreed = signal(false);
  protected readonly plan = signal<PaymentPlan>('Half');
  protected readonly way = linkedSignal<PaymentWay>(() =>
    this.agency.profile()?.acceptsTransfer ? 'Transfer' : 'OnSite',
  );
  /** Half is rounded up to the next dinar, as the server does. */
  protected readonly half = computed(() => {
    const total = this.offer()?.price.totalMillimes ?? 0;
    return Math.min(total, Math.ceil(total / 2000) * 1000);
  });
  protected readonly advance = computed(() =>
    this.plan() === 'Half' ? this.half() : (this.offer()?.price.totalMillimes ?? 0),
  );
  private request = { body: '', key: '' };

  private readonly profile = httpResource<CustomerProfile>(() =>
    this.session.account() && this.agency.slug()
      ? `/api/agencies/${this.agency.slug()}/me/profile`
      : undefined,
  );
  private readonly customer = signal<CustomerInput>(noCustomer());
  protected readonly entry = form(this.customer, customerRules, {
    submission: { action: () => this.book() },
  });

  constructor() {
    pageTitle(() => this.t('Réserver', 'Book'));
    effect(() => {
      if (!this.profile.hasValue()) return;
      const known = this.profile.value();
      this.customer.set({
        ...known,
        email: this.session.account()?.email ?? known.email,
        birthDate: known.birthDate ?? '',
        licenseNumber: known.licenseNumber ?? '',
        licenseIssuedOn: known.licenseIssuedOn ?? '',
      });
    });
  }

  private async book(): Promise<void> {
    const [offer, period] = [this.offer(), this.period()];
    if (!offer || !period) return;
    this.failure.set('');
    this.booking.set(true);
    const body = {
      vehicleId: offer.id,
      ...period,
      expectedTotalMillimes: offer.price.totalMillimes,
      paymentPlan: this.plan(),
      paymentWay: this.way(),
      locale: this.i18n.lang(),
      customer: this.customer(),
    };
    // The same request sent twice, after a cut of the network, makes one reservation.
    const text = JSON.stringify(body);
    if (this.request.body !== text) this.request = { body: text, key: crypto.randomUUID() };
    const mine = `/api/agencies/${this.agency.slug()}/me/reservations`;
    try {
      const created = await this.api.post<BookingCreated>(mine, body, {
        'Idempotency-Key': this.request.key,
      });
      await this.router.navigate(['/a', this.agency.slug(), 'me', created.id]);
    } catch (error) {
      this.failure.set(explain(error, this.i18n));
      if (isCode(error, 'PRICE_CHANGED') || isCode(error, 'VEHICLE_TAKEN')) this.search.reload();
    } finally {
      this.booking.set(false);
    }
  }
}
