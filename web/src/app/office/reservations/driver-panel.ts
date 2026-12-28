import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { form, FormField, FormRoot, required } from '@angular/forms/signals';
import { MatButton } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogClose, MatDialogRef } from '@angular/material/dialog';
import { Api } from '../../core/api';
import type {
  IdentityDocumentKind,
  OfficeReservationDetail,
  SignatureInput,
} from '../../core/api.types';
import { explain } from '../../core/errors';
import { I18n } from '../../core/i18n';
import { keysOf, Labels } from '../../core/labels';
import { Field } from '../../ui/field';
import { SignaturePad } from '../../ui/signature-pad';
import { PanelFrame } from '../../ui/panel-frame';
import { Office } from '../office';

/** Only the drivers named in the contract may drive. After the signature, one more driver is an amendment. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Field, FormField, FormRoot, MatButton, MatDialogClose, PanelFrame, SignaturePad],
  template: `
    <form [formRoot]="entry">
      <fl-panel-frame
        [heading]="t('Ajouter un conducteur', 'Add a driver')"
        [note]="detail.reservation.customerName + ', ' + detail.reservation.code"
      >
        <div class="fl-form">
          <fl-field [label]="t('Prénom et nom', 'Full name')" [of]="entry.fullName"
            ><input class="fl-input" type="text" [formField]="entry.fullName"
          /></fl-field>
          <fl-field [label]="t('Date de naissance', 'Date of birth')" [of]="entry.birthDate"
            ><input class="fl-input" type="date" [formField]="entry.birthDate"
          /></fl-field>
          <fl-field [label]="t('Numéro du permis', 'Licence number')" [of]="entry.licenseNumber"
            ><input class="fl-input" type="text" [formField]="entry.licenseNumber"
          /></fl-field>
          <fl-field
            [label]="t('Permis délivré le', 'Licence issued on')"
            [of]="entry.licenseIssuedOn"
            ><input class="fl-input" type="date" [formField]="entry.licenseIssuedOn"
          /></fl-field>
          @if (signed) {
            <fl-field [label]="t('Pièce d’identité', 'Identity document')">
              <select class="fl-input" [formField]="entry.kind">
                @for (key of identities; track key) {
                  <option [value]="key">{{ labels.identity(key) }}</option>
                }
              </select>
            </fl-field>
            <fl-field [label]="t('Numéro de la pièce', 'Document number')" [of]="entry.number"
              ><input class="fl-input" type="text" autocomplete="off" [formField]="entry.number"
            /></fl-field>
          }
        </div>
        @if (signed) {
          <h3>{{ t('Signature du client', 'Signature of the customer') }}</h3>
          <fl-signature-pad [(signature)]="signature" />
        }
        @if (refusal()) {
          <p class="fl-error" role="alert">{{ refusal() }}</p>
        }
        <ng-container ngProjectAs="[foot]">
          <button
            matButton="filled"
            type="submit"
            [disabled]="(signed && !signature()) || entry().submitting()"
          >
            {{ t('Ajouter', 'Add') }}
          </button>
          <button matButton type="button" mat-dialog-close>{{ t('Revenir', 'Go back') }}</button>
        </ng-container>
      </fl-panel-frame>
    </form>
  `,
})
export class DriverPanel {
  private readonly i18n = inject(I18n);
  private readonly api = inject(Api);
  private readonly office = inject(Office);
  private readonly dialog = inject(MatDialogRef);
  protected readonly detail = inject<OfficeReservationDetail>(MAT_DIALOG_DATA);
  protected readonly t = this.i18n.t;
  protected readonly labels = inject(Labels);
  protected readonly identities = keysOf.identities;
  protected readonly signed = this.detail.reservation.status === 'InProgress';
  protected readonly signature = signal<SignatureInput | null>(null);
  protected readonly refusal = signal('');

  protected readonly entry = form(
    signal({
      fullName: '',
      birthDate: '',
      licenseNumber: '',
      licenseIssuedOn: '',
      kind: 'NationalId' as IdentityDocumentKind,
      number: '',
    }),
    (path) => {
      for (const field of [path.fullName, path.birthDate, path.licenseNumber, path.licenseIssuedOn])
        required(field);
      required(path.number, { when: () => this.signed });
    },
    {
      submission: {
        action: async (field) => {
          const { kind, number, ...driver } = field().value();
          try {
            await this.api.post(
              this.office.api(`reservations/${this.detail.reservation.id}/drivers`),
              {
                driver: { ...driver, document: this.signed ? { kind, number } : null },
                signature: this.signature(),
              },
            );
            this.dialog.close(this.t('Conducteur ajouté.', 'Driver added.'));
          } catch (error) {
            this.refusal.set(explain(error, this.i18n));
          }
        },
      },
    },
  );
}
