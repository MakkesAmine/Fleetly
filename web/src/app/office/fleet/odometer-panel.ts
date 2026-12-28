import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogClose, MatDialogRef } from '@angular/material/dialog';
import { Api } from '../../core/api';
import type { FleetVehicle } from '../../core/api.types';
import { explain } from '../../core/errors';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { PanelFrame } from '../../ui/panel-frame';
import { Office } from '../office';

/** The only way for an odometer to go back: by hand, with a reason that stays in the journal. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButton, MatDialogClose, PanelFrame],
  template: `
    <fl-panel-frame [heading]="t('Corriger le compteur', 'Correct the odometer')" [car]="car">
      <p>
        {{ t('Aujourd’hui', 'Today') }} <strong>{{ format.km(car.odometerKm) }}</strong>.
        {{
          t(
            'Le compteur ne recule jamais seul. Cette correction est écrite dans le journal.',
            'The odometer never goes back by itself. This correction is written in the journal.'
          )
        }}
      </p>
      <label class="fl-label"
        >{{ t('Compteur corrigé', 'Corrected odometer')
        }}<input
          #meter
          class="fl-input"
          type="number"
          min="0"
          [value]="km()"
          (input)="km.set(+meter.value)"
      /></label>
      <label class="fl-label"
        >{{ t('Pourquoi', 'Why')
        }}<input #why class="fl-input" type="text" maxlength="200" (input)="reason.set(why.value)"
      /></label>
      @if (refusal()) {
        <p class="fl-error" role="alert">{{ refusal() }}</p>
      }
      <ng-container ngProjectAs="[foot]">
        <button
          matButton="filled"
          [disabled]="km() === car.odometerKm || reason().trim().length < 3"
          (click)="save()"
        >
          {{ t('Corriger', 'Correct') }}
        </button>
        <button matButton mat-dialog-close>{{ t('Revenir', 'Go back') }}</button>
      </ng-container>
    </fl-panel-frame>
  `,
})
export class OdometerPanel {
  private readonly i18n = inject(I18n);
  private readonly api = inject(Api);
  private readonly office = inject(Office);
  private readonly dialog = inject<MatDialogRef<OdometerPanel, string>>(MatDialogRef);
  protected readonly t = this.i18n.t;
  protected readonly format = inject(Format);
  protected readonly car = inject<FleetVehicle>(MAT_DIALOG_DATA);
  protected readonly km = signal(this.car.odometerKm);
  protected readonly reason = signal('');
  protected readonly refusal = signal('');

  protected async save(): Promise<void> {
    try {
      await this.api.put(this.office.api(`vehicles/${this.car.id}/odometer`), {
        odometerKm: this.km(),
        reason: this.reason().trim(),
      });
      this.dialog.close(this.t('Compteur corrigé.', 'Odometer corrected.'));
    } catch (error) {
      this.refusal.set(explain(error, this.i18n));
    }
  }
}
