import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogClose, MatDialogRef } from '@angular/material/dialog';
import { Api } from '../../core/api';
import type { PlanDto } from '../../core/api.types';
import { explain } from '../../core/errors';
import { I18n } from '../../core/i18n';
import { Labels } from '../../core/labels';
import { CarBrief, PanelFrame } from '../../ui/panel-frame';
import { Office } from '../office';

export interface IntervalData {
  vehicleId: string;
  car: CarBrief;
  row: PlanDto;
}

/** How often one job comes back on this car. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButton, MatDialogClose, PanelFrame],
  template: `
    <fl-panel-frame [heading]="labels.task(data.row.task)" [car]="data.car">
      <p>
        {{
          t(
            'À refaire dès que l’un des deux est atteint. Le carnet du constructeur fait foi.',
            'To do again as soon as one of the two is reached. The booklet of the maker prevails.'
          )
        }}
      </p>
      <div class="fl-form">
        <label class="fl-label"
          >{{ t('Tous les (km)', 'Every (km)')
          }}<input
            #far
            class="fl-input"
            type="number"
            min="100"
            step="1000"
            [value]="km()"
            (input)="km.set(+far.value || null)"
        /></label>
        <label class="fl-label"
          >{{ t('Tous les (mois)', 'Every (months)')
          }}<input
            #long
            class="fl-input"
            type="number"
            min="1"
            [value]="months()"
            (input)="months.set(+long.value || null)"
        /></label>
      </div>
      @if (refusal()) {
        <p class="fl-error" role="alert">{{ refusal() }}</p>
      }
      <ng-container ngProjectAs="[foot]">
        <button matButton="filled" [disabled]="!km() && !months()" (click)="save()">
          {{ t('Enregistrer', 'Save') }}
        </button>
        <button matButton mat-dialog-close>{{ t('Revenir', 'Go back') }}</button>
      </ng-container>
    </fl-panel-frame>
  `,
})
export class IntervalPanel {
  private readonly i18n = inject(I18n);
  private readonly api = inject(Api);
  private readonly office = inject(Office);
  private readonly dialog = inject<MatDialogRef<IntervalPanel, string>>(MatDialogRef);
  protected readonly t = this.i18n.t;
  protected readonly labels = inject(Labels);
  protected readonly data = inject<IntervalData>(MAT_DIALOG_DATA);
  protected readonly km = signal(this.data.row.everyKm);
  protected readonly months = signal(this.data.row.everyMonths);
  protected readonly refusal = signal('');

  protected async save(): Promise<void> {
    try {
      await this.api.put(
        this.office.api(`vehicles/${this.data.vehicleId}/plan/${this.data.row.task}`),
        { everyKm: this.km(), everyMonths: this.months() },
      );
      this.dialog.close(this.t('Plan modifié.', 'Plan changed.'));
    } catch (error) {
      this.refusal.set(explain(error, this.i18n));
    }
  }
}
