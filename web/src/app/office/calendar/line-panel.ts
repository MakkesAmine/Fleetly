import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogClose, MatDialogRef } from '@angular/material/dialog';
import { RouterLink } from '@angular/router';
import { Api } from '../../core/api';
import type { CalendarLine, CalendarVehicle } from '../../core/api.types';
import { explain } from '../../core/errors';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { Labels } from '../../core/labels';
import { MomentField } from '../../ui/moment-field';
import { PanelFrame } from '../../ui/panel-frame';
import { Office } from '../office';

export interface LineData {
  line: CalendarLine;
  vehicle: CalendarVehicle;
  /** Cars free for the same dates: the way to move a reservation without the mouse. */
  free: CalendarVehicle[];
}

/** What a click on the calendar opens. Closes with the car chosen, or "changed". */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButton, MatDialogClose, MomentField, PanelFrame, RouterLink],
  template: `
    <fl-panel-frame [heading]="line.customerName ?? line.title" [car]="data.vehicle">
      @if (line.status) {
        <p class="fl-state" [attr.data-state]="line.status">{{ labels.status(line.status) }}</p>
      } @else {
        <p class="fl-state" [attr.data-state]="line.kind === 'Damage' ? 'Alert' : 'Workshop'">
          {{ labels.block(line.kind) }}
        </p>
      }
      <dl class="fl-facts">
        <dt>{{ t('Début', 'Start') }}</dt>
        <dd>{{ format.moment(line.startsAt) }}</dd>
        <dt>{{ t('Fin', 'End') }}</dt>
        <dd>{{ format.moment(line.rentalEndsAt ?? line.endsAt) }}</dd>
        @if (line.code) {
          <dt>{{ t('Réservation', 'Reservation') }}</dt>
          <dd>{{ line.code }}</dd>
        }
      </dl>
      @if (line.reservationId) {
        <div class="fl-row">
          <a
            matButton="filled"
            mat-dialog-close
            [routerLink]="office.page('reservations', line.reservationId)"
            >{{ t('Ouvrir la réservation', 'Open the reservation') }}</a
          >
          @if (line.status === 'Confirmed') {
            <a
              matButton="outlined"
              mat-dialog-close
              [routerLink]="office.page('reservations', line.reservationId, 'departure')"
              >{{ t('Remettre les clés', 'Hand over the keys') }}</a
            >
          } @else if (line.status === 'InProgress') {
            <a
              matButton="outlined"
              mat-dialog-close
              [routerLink]="office.page('reservations', line.reservationId, 'return')"
              >{{ t('Reprendre la voiture', 'Take the car back') }}</a
            >
          }
        </div>
        @if (movable()) {
          <label class="fl-label">
            {{ t('Déplacer vers', 'Move to') }}
            <select class="fl-input" #target (change)="car.set(target.value)">
              <option value="">
                {{
                  data.free.length
                    ? t('Choisir une voiture libre', 'Choose a free car')
                    : t('Aucune voiture libre à ces dates', 'No car free for these dates')
                }}
              </option>
              @for (option of data.free; track option.id) {
                <option [value]="option.id">
                  {{ option.name }} ({{ option.plate }}), {{ option.className }},
                  {{ labels.gearbox(option.gearbox) }}
                </option>
              }
            </select>
          </label>
          <button matButton="outlined" [disabled]="!car()" (click)="dialog.close(car())">
            {{ t('Déplacer, au même prix', 'Move, at the same price') }}
          </button>
        }
      } @else {
        <fl-moment-field [label]="t('Prête le', 'Ready on')" [(value)]="end" />
        @if (refusal()) {
          <p class="fl-error" role="alert">{{ refusal() }}</p>
        }
        <div class="fl-row">
          <button
            matButton="filled"
            [disabled]="end() === line.endsAt"
            (click)="run(api.put(url(), { endsAt: end() }))"
          >
            {{ t('Changer la date', 'Change the date') }}
          </button>
          <button matButton="outlined" (click)="run(api.delete(url()))">
            {{ t('La voiture est prête', 'The car is ready') }}
          </button>
        </div>
      }
    </fl-panel-frame>
  `,
})
export class LinePanel {
  private readonly i18n = inject(I18n);
  protected readonly api = inject(Api);
  protected readonly dialog = inject<MatDialogRef<LinePanel, string>>(MatDialogRef);
  protected readonly t = this.i18n.t;
  protected readonly format = inject(Format);
  protected readonly labels = inject(Labels);
  protected readonly office = inject(Office);
  protected readonly data = inject<LineData>(MAT_DIALOG_DATA);
  protected readonly line = this.data.line;

  protected readonly car = signal('');
  protected readonly end = signal(this.line.endsAt);
  protected readonly refusal = signal('');
  protected readonly movable = computed(
    () => this.line.status === 'Confirmed' || this.line.status === 'PendingPayment',
  );
  protected readonly url = () => this.office.api(`blocks/${this.line.id}`);

  protected async run(work: Promise<unknown>): Promise<void> {
    try {
      await work;
      this.dialog.close('changed');
    } catch (error) {
      this.refusal.set(explain(error, this.i18n));
    }
  }
}
