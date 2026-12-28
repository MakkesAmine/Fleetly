import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogClose, MatDialogRef } from '@angular/material/dialog';
import { Api } from '../../core/api';
import type { OfficeReservationDetail } from '../../core/api.types';
import { explain } from '../../core/errors';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { PanelFrame } from '../../ui/panel-frame';
import { Receipt } from '../../ui/receipt';
import { Office } from '../office';

/** What can still be received: the balance once the reservation is firm, the whole price before. */
export const toReceive = ({ reservation, account }: OfficeReservationDetail) =>
  Math.max(
    0,
    ['Confirmed', 'InProgress', 'Completed'].includes(reservation.status)
      ? account.balanceMillimes
      : reservation.status === 'Cancelled'
        ? 0
        : reservation.totalMillimes - account.receivedMillimes,
  );

/** Money received from the customer or given back. Fleetly writes it down; it never moves any. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButton, MatDialogClose, PanelFrame, Receipt],
  template: `
    <fl-panel-frame
      [heading]="
        back
          ? t('Noter un remboursement', 'Record a refund')
          : t('Noter un paiement', 'Record a payment')
      "
      [note]="data.detail.reservation.customerName + ', ' + data.detail.reservation.code"
    >
      <p>
        @if (back) {
          {{ t('À rendre au client :', 'To give back to the customer:') }}
          <strong>{{ format.money(due) }}</strong>.
          {{
            t(
              'Rendez la somme, puis notez-la ici.',
              'Give the money back, then write it down here.'
            )
          }}
        } @else {
          {{ t('Reste à payer :', 'Left to pay:') }} <strong>{{ format.money(due) }}</strong>.
          @if (advance > 0) {
            {{ t('Il faut', 'It takes') }} {{ format.money(advance) }}
            {{ t('pour confirmer la réservation.', 'to confirm the reservation.') }}
          }
        }
      </p>
      <fl-receipt
        [due]="due"
        [expected]="advance > 0 ? advance : due"
        [first]="transfer ? 'BankTransfer' : 'Cash'"
        [known]="back ? '' : (data.detail.reservation.transferReference ?? '')"
        [partial]="true"
        [always]="true"
      />
      @if (refusal()) {
        <p class="fl-error" role="alert">{{ refusal() }}</p>
      }
      <ng-container ngProjectAs="[foot]">
        <button matButton="filled" [disabled]="!payment() || busy()" (click)="save()">
          {{
            back
              ? t('J’ai rendu cette somme', 'I gave this amount back')
              : t('J’ai reçu cette somme', 'I received this amount')
          }}
        </button>
        <button matButton mat-dialog-close>{{ t('Revenir', 'Go back') }}</button>
      </ng-container>
    </fl-panel-frame>
  `,
})
export class MoneyPanel {
  private readonly i18n = inject(I18n);
  private readonly api = inject(Api);
  private readonly office = inject(Office);
  private readonly dialog = inject<MatDialogRef<MoneyPanel, string>>(MatDialogRef);
  protected readonly t = this.i18n.t;
  protected readonly format = inject(Format);
  protected readonly data = inject<{ detail: OfficeReservationDetail; back: boolean }>(
    MAT_DIALOG_DATA,
  );
  protected readonly back = this.data.back;
  protected readonly due = this.back
    ? -this.data.detail.account.balanceMillimes
    : toReceive(this.data.detail);
  protected readonly advance =
    this.data.detail.reservation.status === 'PendingPayment'
      ? this.data.detail.reservation.advanceMillimes - this.data.detail.account.receivedMillimes
      : 0;
  protected readonly transfer = this.data.detail.reservation.paymentWay === 'Transfer';

  private readonly receipt = viewChild(Receipt);
  protected readonly payment = computed(() => this.receipt()?.payment() ?? null);
  protected readonly busy = signal(false);
  protected readonly refusal = signal('');
  private request = { body: '', key: '' };

  protected async save(): Promise<void> {
    const payment = this.payment()!;
    this.busy.set(true);
    this.refusal.set('');
    // The same click sent twice, after a cut of the network, is one payment.
    const text = JSON.stringify(payment);
    if (this.request.body !== text) this.request = { body: text, key: crypto.randomUUID() };
    const { id } = this.data.detail.reservation;
    try {
      await this.api.post(
        this.office.api(`reservations/${id}/${this.back ? 'refunds' : 'payments'}`),
        payment,
        { 'Idempotency-Key': this.request.key },
      );
      this.dialog.close(
        `${this.format.money(payment.amountMillimes)} ${this.back ? this.t('rendus, c’est noté.', 'given back, recorded.') : this.t('reçus, c’est noté.', 'received, recorded.')}`,
      );
    } catch (error) {
      this.refusal.set(explain(error, this.i18n));
    } finally {
      this.busy.set(false);
    }
  }
}
