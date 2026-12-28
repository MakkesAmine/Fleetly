import { httpResource } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  linkedSignal,
  signal,
} from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogClose, MatDialogRef } from '@angular/material/dialog';
import { Api, kept } from '../../core/api';
import type {
  FleetVehicle,
  OfficeReservationDetail,
  ReplacementOption,
  SignatureInput,
} from '../../core/api.types';
import { explain } from '../../core/errors';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { Labels } from '../../core/labels';
import { CarPhoto } from '../../ui/car-photo';
import { FuelGauge } from '../../ui/fuel-gauge';
import { SignaturePad } from '../../ui/signature-pad';
import { carOf, PanelFrame } from '../../ui/panel-frame';
import { Office } from '../office';

/** The car broke down on the way: the customer leaves with another one, and signs the amendment. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CarPhoto, FuelGauge, MatButton, MatDialogClose, PanelFrame, SignaturePad],
  template: `
    <fl-panel-frame [heading]="t('Donner une autre voiture', 'Give another car')" [car]="before">
      <p>
        {{
          t(
            'Le contrat continue, au même prix, avec un avenant.',
            'The contract goes on, at the same price, with an amendment.'
          )
        }}
      </p>
      <label class="fl-label">
        {{ t('Nouvelle voiture', 'New car') }}
        <select class="fl-input" #pick (change)="chosen.set(pick.value)">
          @for (car of options(); track car.vehicleId) {
            <option [value]="car.vehicleId" [selected]="car.vehicleId === chosen()">
              {{ car.name }} ({{ car.plate }}), {{ car.className }},
              {{ labels.gearbox(car.gearbox) }}
            </option>
          } @empty {
            <option value="">
              {{ t('Aucune voiture libre jusqu’au retour', 'No car free until the return') }}
            </option>
          }
        </select>
      </label>
      <h3>{{ before.name }}, {{ t('qui revient', 'coming back') }}</h3>
      <label class="fl-label">
        {{ t('Kilométrage', 'Odometer') }}
        <input
          #old
          class="fl-input"
          type="number"
          [min]="detail.vehicleOdometerKm"
          [value]="oldKm()"
          (input)="oldKm.set(+old.value)"
        />
      </label>
      <fl-fuel-gauge [(eighths)]="oldFuel" />
      @if (car(); as next) {
        <h3>{{ next.name }}, {{ t('qui part', 'leaving') }}</h3>
        <fl-car-photo
          [photo]="next.photoKey"
          [body]="next.body"
          [paint]="next.paint"
          sizes="490px"
        />
        <label class="fl-label">
          {{ t('Kilométrage', 'Odometer') }}
          <input
            #new
            class="fl-input"
            type="number"
            [min]="next.odometerKm"
            [value]="newKm()"
            (input)="newKm.set(+new.value)"
          />
        </label>
        <fl-fuel-gauge [(eighths)]="newFuel" />
      }
      <label class="fl-label">
        {{ t('Ce qui est arrivé', 'What happened') }}
        <textarea
          class="fl-input"
          maxlength="1000"
          #note
          (input)="words.set(note.value)"
        ></textarea>
      </label>
      <h3>{{ t('Signature du client', 'Signature of the customer') }}</h3>
      <fl-signature-pad [(signature)]="signature" />
      @if (refusal()) {
        <p class="fl-error" role="alert">{{ refusal() }}</p>
      }
      <ng-container ngProjectAs="[foot]">
        <button matButton="filled" [disabled]="!car() || !signature() || busy()" (click)="swap()">
          {{ t('Remettre les nouvelles clés', 'Hand over the new keys') }}
        </button>
        <button matButton mat-dialog-close>{{ t('Revenir', 'Go back') }}</button>
      </ng-container>
    </fl-panel-frame>
  `,
})
export class SubstitutePanel {
  private readonly i18n = inject(I18n);
  private readonly api = inject(Api);
  private readonly office = inject(Office);
  private readonly dialog = inject(MatDialogRef);
  protected readonly t = this.i18n.t;
  protected readonly format = inject(Format);
  protected readonly labels = inject(Labels);
  protected readonly detail = inject<OfficeReservationDetail>(MAT_DIALOG_DATA);

  protected readonly before = carOf(this.detail.reservation);

  private readonly url = (path: string) =>
    this.office.api(`reservations/${this.detail.reservation.id}/${path}`);
  protected readonly options = kept(
    httpResource<ReplacementOption[]>(() => this.url('substitutes')),
  );
  private readonly fleet = kept(httpResource<FleetVehicle[]>(() => this.office.api('vehicles')));
  protected readonly chosen = linkedSignal(() => this.options()?.[0]?.vehicleId ?? '');
  protected readonly car = computed(() =>
    this.fleet()?.find((vehicle) => vehicle.id === this.chosen()),
  );
  protected readonly oldKm = signal(this.detail.vehicleOdometerKm);
  protected readonly oldFuel = signal(4);
  protected readonly newKm = linkedSignal(() => this.car()?.odometerKm ?? 0);
  protected readonly newFuel = linkedSignal(() => this.car()?.fuelEighths ?? 8);
  protected readonly words = signal('');
  protected readonly signature = signal<SignatureInput | null>(null);
  protected readonly busy = signal(false);
  protected readonly refusal = signal('');

  protected async swap(): Promise<void> {
    this.busy.set(true);
    try {
      await this.api.post(this.url('substitution'), {
        vehicleId: this.chosen(),
        oldOdometerKm: this.oldKm(),
        oldFuelEighths: this.oldFuel(),
        newOdometerKm: this.newKm(),
        newFuelEighths: this.newFuel(),
        note: this.words().trim(),
        signature: this.signature(),
      });
      this.dialog.close(
        `${this.detail.reservation.customerName} ${this.t('repart en', 'leaves with')} ${this.car()!.name}.`,
      );
    } catch (error) {
      this.refusal.set(explain(error, this.i18n));
    } finally {
      this.busy.set(false);
    }
  }
}
