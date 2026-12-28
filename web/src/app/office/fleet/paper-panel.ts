import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { form, FormField, FormRoot, required } from '@angular/forms/signals';
import { MatButton } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogClose, MatDialogRef } from '@angular/material/dialog';
import { Api } from '../../core/api';
import type { PaperDto, VehicleDocumentKind } from '../../core/api.types';
import { explain } from '../../core/errors';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { Labels } from '../../core/labels';
import { Field } from '../../ui/field';
import { CarBrief, PanelFrame } from '../../ui/panel-frame';
import { Office } from '../office';

export interface PaperData {
  vehicleId: string;
  car: CarBrief;
  kind: VehicleDocumentKind;
  previous?: PaperDto;
}

/** A renewed paper: the old one stays in the history. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Field, FormField, FormRoot, MatButton, MatDialogClose, PanelFrame],
  template: `
    <form [formRoot]="entry">
      <fl-panel-frame
        [heading]="t('Renouveler', 'Renew') + t(' :', ':') + ' ' + labels.paper(data.kind)"
        [car]="data.car"
      >
        @if (data.previous; as previous) {
          <p class="fl-notice">
            {{ t('Le papier actuel finit le', 'The present paper ends on') }}
            <strong>{{ format.shortDay(previous.expiresOn) }}</strong>.
          </p>
        }
        <div class="fl-form">
          <fl-field class="wide" [label]="t('Numéro', 'Number')" [of]="entry.reference"
            ><input class="fl-input" type="text" [formField]="entry.reference"
          /></fl-field>
          <fl-field [label]="t('Délivré le', 'Issued on')" [of]="entry.issuedOn"
            ><input class="fl-input" type="date" [formField]="entry.issuedOn"
          /></fl-field>
          <fl-field [label]="t('Valable jusqu’au', 'Valid until')" [of]="entry.expiresOn"
            ><input class="fl-input" type="date" [formField]="entry.expiresOn"
          /></fl-field>
        </div>
        @if (refusal()) {
          <p class="fl-error" role="alert">{{ refusal() }}</p>
        }
        <ng-container ngProjectAs="[foot]">
          <button matButton="filled" type="submit" [disabled]="entry().submitting()">
            {{ t('Enregistrer', 'Save') }}
          </button>
          <button matButton type="button" mat-dialog-close>{{ t('Revenir', 'Go back') }}</button>
        </ng-container>
      </fl-panel-frame>
    </form>
  `,
})
export class PaperPanel {
  private readonly i18n = inject(I18n);
  private readonly api = inject(Api);
  private readonly office = inject(Office);
  private readonly dialog = inject<MatDialogRef<PaperPanel, string>>(MatDialogRef);
  protected readonly t = this.i18n.t;
  protected readonly labels = inject(Labels);
  protected readonly data = inject<PaperData>(MAT_DIALOG_DATA);
  protected readonly format = inject(Format);
  protected readonly refusal = signal('');
  protected readonly entry = form(
    signal({ reference: '', issuedOn: '', expiresOn: '' }),
    (path) => {
      for (const field of [path.reference, path.issuedOn, path.expiresOn]) required(field);
    },
    {
      submission: {
        action: async (field) => {
          try {
            await this.api.post(this.office.api(`vehicles/${this.data.vehicleId}/papers`), {
              kind: this.data.kind,
              ...field().value(),
            });
            this.dialog.close(this.t('Papier enregistré.', 'Paper saved.'));
          } catch (error) {
            this.refusal.set(explain(error, this.i18n));
          }
        },
      },
    },
  );
}
