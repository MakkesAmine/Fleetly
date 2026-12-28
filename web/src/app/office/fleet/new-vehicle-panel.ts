import { httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { form, FormField, FormRoot, max, min, minLength, required } from '@angular/forms/signals';
import { MatButton } from '@angular/material/button';
import { MatDialogClose, MatDialogRef } from '@angular/material/dialog';
import { Api, kept } from '../../core/api';
import type {
  FuelType,
  Gearbox,
  NewVehicleRequest,
  PricedClass,
  VehicleBody,
} from '../../core/api.types';
import type { CarModel } from '../../core/car-models';
import { explain } from '../../core/errors';
import { I18n } from '../../core/i18n';
import { keysOf, Labels } from '../../core/labels';
import { Field } from '../../ui/field';
import { ModelPicker } from '../../ui/model-picker';
import { PanelFrame } from '../../ui/panel-frame';
import { Office } from '../office';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Field, FormField, FormRoot, MatButton, MatDialogClose, ModelPicker, PanelFrame],
  template: `
    <form [formRoot]="entry">
      <fl-panel-frame
        [heading]="t('Ajouter une voiture', 'Add a car')"
        [note]="
          t(
            'Choisissez son modèle : la fiche se remplit en partie.',
            'Choose its model: part of the record fills in.'
          )
        "
      >
        <fl-model-picker
          [photo]="car().photoKey"
          (photoChange)="look($event)"
          (picked)="fill($event)"
        />
        <div class="fl-form">
          <fl-field
            [label]="t('Nom affiché aux clients', 'Name shown to customers')"
            [of]="entry.name"
            ><input class="fl-input" type="text" [formField]="entry.name"
          /></fl-field>
          <fl-field
            [label]="t('Plaque', 'Plate')"
            [hint]="t('Comme 245 TU 1234', 'Such as 245 TU 1234')"
            [of]="entry.plate"
            ><input class="fl-input" type="text" [formField]="entry.plate"
          /></fl-field>
          <fl-field [label]="t('Catégorie', 'Class')" [of]="entry.classId">
            <select class="fl-input" [formField]="entry.classId">
              <option value="">{{ t('Choisir', 'Choose') }}</option>
              @for (row of classes(); track row.id) {
                <option [value]="row.id">{{ row.name }}</option>
              }
            </select>
          </fl-field>
          <fl-field [label]="t('Carrosserie', 'Body')">
            <select class="fl-input" [formField]="entry.body">
              @for (key of keys.bodies; track key) {
                <option [value]="key">{{ labels.body(key) }}</option>
              }
            </select>
          </fl-field>
          <fl-field [label]="t('Couleur', 'Colour')"
            ><input class="fl-input" type="color" [formField]="entry.paint"
          /></fl-field>
          <fl-field [label]="t('Énergie', 'Energy')">
            <select class="fl-input" [formField]="entry.fuel">
              @for (key of keys.fuels; track key) {
                <option [value]="key">{{ labels.fuel(key) }}</option>
              }
            </select>
          </fl-field>
          <fl-field [label]="t('Boîte', 'Gearbox')">
            <select class="fl-input" [formField]="entry.gearbox">
              @for (key of keys.gearboxes; track key) {
                <option [value]="key">{{ labels.gearbox(key) }}</option>
              }
            </select>
          </fl-field>
          <fl-field [label]="t('Places', 'Seats')" [of]="entry.seats"
            ><input class="fl-input" type="number" [formField]="entry.seats"
          /></fl-field>
          <fl-field
            [label]="t('Puissance fiscale (CV)', 'Fiscal power (HP)')"
            [hint]="t('Elle fixe l’âge maximum de location.', 'It sets the maximum rental age.')"
            [of]="entry.fiscalPower"
          >
            <input class="fl-input" type="number" [formField]="entry.fiscalPower" />
          </fl-field>
          <fl-field
            [label]="t('Première mise en circulation', 'First registration')"
            [of]="entry.firstRegisteredOn"
            ><input class="fl-input" type="date" [formField]="entry.firstRegisteredOn"
          /></fl-field>
          <fl-field [label]="t('Kilométrage', 'Odometer')" [of]="entry.odometerKm"
            ><input class="fl-input" type="number" [formField]="entry.odometerKm"
          /></fl-field>
        </div>
        @if (refusal()) {
          <p class="fl-error" role="alert">{{ refusal() }}</p>
        }
        <ng-container ngProjectAs="[foot]">
          <button matButton="filled" type="submit" [disabled]="entry().submitting()">
            {{ t('Ajouter au parc', 'Add to the fleet') }}
          </button>
          <button matButton type="button" mat-dialog-close>{{ t('Revenir', 'Go back') }}</button>
        </ng-container>
      </fl-panel-frame>
    </form>
  `,
})
export class NewVehiclePanel {
  private readonly i18n = inject(I18n);
  private readonly api = inject(Api);
  private readonly office = inject(Office);
  private readonly dialog = inject<MatDialogRef<NewVehiclePanel, string>>(MatDialogRef);
  protected readonly t = this.i18n.t;
  protected readonly labels = inject(Labels);
  protected readonly keys = keysOf;
  protected readonly classes = kept(httpResource<PricedClass[]>(() => this.office.api('classes')));
  protected readonly refusal = signal('');

  protected readonly car = signal<NewVehicleRequest>({
    classId: '',
    name: '',
    plate: '',
    body: 'Hatch' as VehicleBody,
    paint: '#58b7a6',
    fuel: 'Petrol' as FuelType,
    gearbox: 'Manual' as Gearbox,
    seats: 5,
    fiscalPower: 5,
    firstRegisteredOn: '',
    odometerKm: 0,
    photoKey: null,
    modelYear: null,
  });
  protected look = (photoKey: string | null) => this.car.update((car) => ({ ...car, photoKey }));
  protected fill = ({ name, body, paint, seats, fiscalPower }: CarModel) =>
    this.car.update((car) => ({ ...car, name, body, paint, seats, fiscalPower }));

  protected readonly entry = form(
    this.car,
    (path) => {
      for (const field of [path.name, path.plate, path.classId, path.firstRegisteredOn])
        required(field);
      minLength(path.name, 2);
      min(path.seats, 1);
      max(path.seats, 9);
      min(path.fiscalPower, 1);
      max(path.fiscalPower, 40);
      min(path.odometerKm, 0);
    },
    {
      submission: {
        action: async (field) => {
          try {
            this.dialog.close(
              await this.api.post<string>(this.office.api('vehicles'), {
                ...field().value(),
                modelYear: +field().value().firstRegisteredOn.slice(0, 4),
              }),
            );
          } catch (error) {
            this.refusal.set(explain(error, this.i18n));
          }
        },
      },
    },
  );
}
