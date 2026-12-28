import type { ComponentType } from '@angular/cdk/portal';
import { httpResource } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  Injector,
  input,
  untracked,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButton } from '@angular/material/button';
import { Router, RouterLink } from '@angular/router';
import { Api, kept } from '../../core/api';
import type { DriverDto, OfficeReservationDetail, PaymentDto } from '../../core/api.types';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { Labels } from '../../core/labels';
import { Live } from '../../core/live';
import { pageTitle } from '../../core/page-title';
import { printPdf } from '../../core/print';
import { Ask } from '../../ui/ask';
import { CarPhoto } from '../../ui/car-photo';
import { CarPlan } from '../../ui/car-plan';
import { Documents } from '../../ui/documents';
import { Drawer } from '../../ui/drawer';
import { Icon } from '../../ui/icon';
import { Plate } from '../../ui/plate';
import { PriceTable } from '../../ui/price-table';
import { Say } from '../../ui/say';
import { Office } from '../office';
import { DriverPanel } from './driver-panel';
import { ExtendPanel } from './extend-panel';
import { LatePanel } from './late-panel';
import { Messages } from './messages';
import { MoneyPanel, toReceive } from './money-panel';
import { SubstitutePanel } from './substitute-panel';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CarPhoto, CarPlan, Documents, Icon, MatButton, Messages, Plate, PriceTable, RouterLink],
  templateUrl: './reservation.html',
  styleUrl: './reservation.scss',
})
export default class Reservation {
  private readonly api = inject(Api);
  private readonly ask = inject(Ask);
  private readonly say = inject(Say);
  private readonly drawer = inject(Drawer);
  private readonly injector = inject(Injector);
  private readonly router = inject(Router);
  protected readonly i18n = inject(I18n);
  protected readonly t = this.i18n.t;
  protected readonly format = inject(Format);
  protected readonly labels = inject(Labels);
  protected readonly office = inject(Office);

  readonly id = input.required<string>();
  /** "car" opens the change of car at once, from the breakdown panel. */
  readonly change = input<string>();

  private readonly url = computed(() => this.office.api(`reservations/${this.id()}`));
  protected readonly resource = httpResource<OfficeReservationDetail>(() =>
    this.office.slug() ? this.url() : undefined,
  );
  protected readonly detail = kept(this.resource);
  protected readonly toReceive = computed(() => toReceive(this.detail()!));
  protected readonly toGiveBack = computed(() =>
    Math.max(0, -this.detail()!.account.balanceMillimes),
  );
  protected readonly late = computed(() => {
    const reservation = this.detail()?.reservation;
    return reservation?.status === 'InProgress' && Date.parse(reservation.endsAt) < Date.now();
  });

  constructor() {
    pageTitle(
      () => this.detail()?.reservation.customerName ?? this.t('Réservation', 'Reservation'),
    );
    inject(Live)
      .calendar.pipe(takeUntilDestroyed())
      .subscribe(() => this.resource.reload());
    let opened = false;
    effect(() => {
      if (opened || this.change() !== 'car' || this.detail()?.reservation.status !== 'InProgress')
        return;
      opened = true;
      untracked(() => void this.substitute());
    });
  }

  protected readonly contractState = computed(() => {
    const contract = this.detail()?.contract;
    if (contract?.status !== 'Draft')
      return {
        state: 'Confirmed',
        words: contract?.signedAt
          ? `${this.t('Signé le', 'Signed on')} ${this.format.shortDay(contract.signedAt)}`
          : this.t('Signé', 'Signed'),
      };
    if (contract.link?.openedAt)
      return {
        state: 'Confirmed',
        words: `${this.t('Lu par le client le', 'Read by the customer on')} ${this.format.shortDay(contract.link.openedAt)}`,
      };
    if (contract.link)
      return { state: 'Pending', words: this.t('Envoyé au client', 'Sent to the customer') };
    return contract.filled
      ? { state: 'Pending', words: this.t('Prêt à signer', 'Ready to sign') }
      : this.detail()!.drivers.every((driver) => driver.document)
        ? {
            state: 'Pending',
            words: this.t('À vérifier avec le client', 'To check with the customer'),
          }
        : {
            state: 'Soon',
            words: this.t('Pièce d’identité à noter', 'Identity document to fill in'),
          };
  });
  /** A reservation cancelled before the signature has no contract to show. */
  protected written = (contract: OfficeReservationDetail['contract']) =>
    contract && (contract.signedAt || contract.status === 'Draft') ? contract : null;
  protected print = () => printPdf(`${this.url()}/contract/file`);

  protected extend = () => this.panel(ExtendPanel, 'pop');
  protected substitute = () => this.panel(SubstitutePanel);
  protected declareLate = () => this.panel(LatePanel);
  protected addDriver = () => this.panel(DriverPanel, 'pop');

  protected money = (back: boolean) =>
    this.panel(MoneyPanel, 'pop', { detail: this.detail()!, back });

  private async panel(
    panel: ComponentType<unknown>,
    how: 'open' | 'pop' = 'open',
    data: unknown = this.detail()!,
  ): Promise<void> {
    const done = await this.drawer[how]<unknown, string>(panel, data, this.injector);
    if (this.change()) void this.router.navigate([], { replaceUrl: true });
    if (!done) return;
    this.say.done(done);
    this.resource.reload();
  }

  protected async removeDriver(driver: DriverDto): Promise<void> {
    if (
      await this.say.after(
        this.api.delete(`${this.url()}/drivers/${driver.id}`),
        `${driver.fullName} ${this.t('est retiré.', 'is removed.')}`,
      )
    )
      this.resource.reload();
  }

  /** The employee trusts the customer: the reservation is firm, the whole price is paid with the keys. */
  protected async confirm(): Promise<void> {
    const yes = await this.ask.confirm({
      title: this.t(
        'Confirmer sans attendre le paiement ?',
        'Confirm without waiting for payment?',
      ),
      text: this.t(
        'La voiture est promise à ce client. Tout ce qui reste sera à encaisser avant de remettre les clés.',
        'The car is promised to this customer. All that is left will be collected before the keys are handed over.',
      ),
      yes: this.t('Confirmer la réservation', 'Confirm the reservation'),
    });
    if (
      yes &&
      (await this.say.after(
        this.api.post(`${this.url()}/confirmation`),
        this.t(
          'Réservation confirmée, le client est prévenu.',
          'Reservation confirmed, the customer is told.',
        ),
      ))
    )
      this.resource.reload();
  }

  protected async correct(payment: PaymentDto): Promise<void> {
    const reason = await this.ask.confirm({
      title: this.t('Corriger cette ligne ?', 'Correct this line?'),
      text: `${this.format.money(payment.amountMillimes)}, ${this.labels.method(payment.method).toLowerCase()}. ${this.t('Elle reste écrite, avec une ligne inverse à côté.', 'It stays written, with the opposite line beside it.')}`,
      reason: this.t('Motif, écrit dans le journal', 'Reason, written in the journal'),
      yes: this.t('Annuler cette ligne', 'Cancel this line'),
      serious: true,
    });
    if (
      reason &&
      (await this.say.after(
        this.api.post(this.office.api(`payments/${payment.id}/correction`), { reason }),
        this.t('Ligne corrigée.', 'Line corrected.'),
      ))
    )
      this.resource.reload();
  }

  protected async cancel(): Promise<void> {
    const reason = await this.ask.confirm({
      title: this.t('Annuler cette réservation ?', 'Cancel this reservation?'),
      text: this.t(
        "L'annulation vient de l'agence : tout ce que le client a payé est à lui rendre, et la voiture redevient libre.",
        'The agency cancels: all that the customer paid is to give back, and the car is free again.',
      ),
      reason: this.t('Motif, écrit dans le journal', 'Reason, written in the journal'),
      yes: this.t('Annuler la réservation', 'Cancel the reservation'),
      serious: true,
    });
    if (
      reason &&
      (await this.say.after(
        this.api.post(`${this.url()}/cancellation`, { reason }),
        this.t('Réservation annulée.', 'Reservation cancelled.'),
      ))
    )
      this.resource.reload();
  }
}
