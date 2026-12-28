import { httpResource } from '@angular/common/http';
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
import type {
  ExtensionPreview,
  OfficeReservationDetail,
  SignatureInput,
} from '../../core/api.types';
import { explain } from '../../core/errors';
import { I18n } from '../../core/i18n';
import { MomentField } from '../../ui/moment-field';
import { PriceTable } from '../../ui/price-table';
import { Receipt } from '../../ui/receipt';
import { SignaturePad } from '../../ui/signature-pad';
import { carOf, PanelFrame } from '../../ui/panel-frame';
import { Office } from '../office';

/** The customer keeps the car longer: price of the added days, amendment signed, invoice. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButton, MatDialogClose, MomentField, PanelFrame, PriceTable, Receipt, SignaturePad],
  template: `
    <fl-panel-frame [heading]="t('Prolonger la location', 'Extend the rental')" [car]="car">
      <fl-moment-field [label]="t('Nouveau retour', 'New return')" [(value)]="end" />
      @if (preview.error()) {
        <p class="fl-error" role="alert">{{ failure() }}</p>
      } @else if (preview.hasValue()) {
        @let seen = preview.value();
        @if (!seen.carIsFree) {
          <p class="fl-notice">
            {{
              t(
                'La voiture est promise à un autre client avant cette date. Choisissez un retour plus tôt, ou changez la voiture du client suivant dans le calendrier.',
                'The car is promised to another customer before that date. Choose an earlier return, or change the car of the next customer in the calendar.'
              )
            }}
          </p>
        } @else {
          @if (seen.price) {
            <fl-price-table [quote]="seen.price" [total]="t('Supplément', 'Extra')" />
            <fl-receipt [due]="seen.price.totalMillimes" [partial]="true" />
            <p class="fl-quiet">
              {{
                t(
                  'Le client peut aussi payer au retour : la somme reste due.',
                  'The customer can also pay at the return: the amount stays due.'
                )
              }}
            </p>
          } @else {
            <p class="fl-quiet">{{ t('Aucun jour de plus à payer.', 'No extra day to pay.') }}</p>
          }
          <h3>{{ t('Signature du client', 'Signature of the customer') }}</h3>
          <fl-signature-pad [(signature)]="signature" />
          @if (refusal()) {
            <p class="fl-error" role="alert">{{ refusal() }}</p>
          }
        }
      }
      <ng-container ngProjectAs="[foot]">
        <button matButton="filled" [disabled]="!ready()" (click)="extend()">
          {{ t("Signer l'avenant", 'Sign the amendment') }}
        </button>
        <button matButton mat-dialog-close>{{ t('Revenir', 'Go back') }}</button>
      </ng-container>
    </fl-panel-frame>
  `,
})
export class ExtendPanel {
  private readonly i18n = inject(I18n);
  private readonly api = inject(Api);
  private readonly office = inject(Office);
  private readonly dialog = inject(MatDialogRef);
  private readonly detail = inject<OfficeReservationDetail>(MAT_DIALOG_DATA);
  protected readonly t = this.i18n.t;

  protected readonly end = signal(
    new Date(Date.parse(this.detail.reservation.endsAt) + 86_400_000).toISOString(),
  );
  protected readonly signature = signal<SignatureInput | null>(null);
  private readonly receipt = viewChild(Receipt);
  protected readonly busy = signal(false);
  protected readonly refusal = signal('');
  private readonly url = this.office.api(`reservations/${this.detail.reservation.id}/extension`);
  protected readonly preview = httpResource<ExtensionPreview>(() => ({
    url: this.url,
    params: { newEnd: this.end() },
  }));
  protected readonly failure = computed(() => explain(this.preview.error(), this.i18n));

  protected readonly car = carOf(this.detail.reservation);
  protected readonly ready = computed(
    () =>
      this.preview.hasValue() &&
      this.preview.value().carIsFree &&
      !!this.signature() &&
      !this.busy(),
  );

  protected async extend(): Promise<void> {
    this.busy.set(true);
    try {
      await this.api.post(this.url, {
        newEnd: this.end(),
        expectedMillimes: this.preview.value()?.price?.totalMillimes ?? 0,
        signature: this.signature(),
        payment: this.receipt()?.payment() ?? null,
      });
      this.dialog.close(
        this.t('Location prolongée, avenant signé.', 'Rental extended, amendment signed.'),
      );
    } catch (error) {
      this.refusal.set(explain(error, this.i18n));
      this.preview.reload();
    } finally {
      this.busy.set(false);
    }
  }
}
