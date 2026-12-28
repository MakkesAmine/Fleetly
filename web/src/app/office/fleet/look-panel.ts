import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogClose, MatDialogRef } from '@angular/material/dialog';
import { Api } from '../../core/api';
import type { FleetVehicle } from '../../core/api.types';
import { explain } from '../../core/errors';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { ModelPicker } from '../../ui/model-picker';
import { PanelFrame } from '../../ui/panel-frame';
import { Office } from '../office';

/** What customers see of a car: its name, its photo, its colour, its year. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButton, MatDialogClose, ModelPicker, PanelFrame],
  template: `
    <fl-panel-frame [heading]="t('Modifier la fiche', 'Edit the record')" [car]="car">
      <fl-model-picker [(photo)]="photo" (picked)="name.set($event.name)" />
      <div class="fl-form">
        <label class="fl-label wide"
          >{{ t('Nom affiché aux clients', 'Name shown to customers')
          }}<input
            #label
            class="fl-input"
            type="text"
            maxlength="80"
            [value]="name()"
            (input)="name.set(label.value)"
        /></label>
        <label class="fl-label"
          >{{ t('Année du modèle', 'Model year')
          }}<input
            #made
            class="fl-input"
            type="number"
            min="1980"
            [max]="next"
            [value]="year()"
            (input)="year.set(made.value ? +made.value : null)"
        /></label>
        <label class="fl-label"
          >{{ t('Couleur', 'Colour')
          }}<input
            #colour
            class="fl-input"
            type="color"
            [value]="paint()"
            (input)="paint.set(colour.value)"
        /></label>
      </div>
      @if (refusal()) {
        <p class="fl-error" role="alert">{{ refusal() }}</p>
      }
      <ng-container ngProjectAs="[foot]">
        <button matButton="filled" [disabled]="name().trim().length < 2" (click)="save()">
          {{ t('Enregistrer', 'Save') }}
        </button>
        <button matButton mat-dialog-close>{{ t('Revenir', 'Go back') }}</button>
      </ng-container>
    </fl-panel-frame>
  `,
})
export class LookPanel {
  private readonly i18n = inject(I18n);
  private readonly api = inject(Api);
  private readonly office = inject(Office);
  private readonly dialog = inject<MatDialogRef<LookPanel, string>>(MatDialogRef);
  protected readonly t = this.i18n.t;
  protected readonly car = inject<FleetVehicle>(MAT_DIALOG_DATA);
  protected readonly next = +inject(Format).today().slice(0, 4) + 1;
  protected readonly photo = signal(this.car.photoKey);
  protected readonly name = signal(this.car.name);
  protected readonly year = signal(this.car.modelYear);
  protected readonly paint = signal(this.car.paint);
  protected readonly refusal = signal('');

  protected async save(): Promise<void> {
    try {
      await this.api.put(this.office.api(`vehicles/${this.car.id}`), {
        name: this.name().trim(),
        paint: this.paint(),
        photoKey: this.photo(),
        modelYear: this.year(),
      });
      this.dialog.close(this.t('Fiche modifiée.', 'Record changed.'));
    } catch (error) {
      this.refusal.set(explain(error, this.i18n));
    }
  }
}
