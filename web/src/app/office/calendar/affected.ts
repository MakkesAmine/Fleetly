import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  model,
} from '@angular/core';
import type { AffectedReservation, Resolution } from '../../core/api.types';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { Labels } from '../../core/labels';

/** The customers whose car is taken away: each gets another car, already chosen, or gets all their money back. */
@Component({
  selector: 'fl-affected',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (moved(); as count) {
      <p>
        {{
          i18n.count(
            count,
            [
              'client change de voiture. Son prix ne bouge pas.',
              'clients changent de voiture. Leur prix ne bouge pas.',
            ],
            [
              'customer changes car. Their price stays the same.',
              'customers change car. Their price stays the same.',
            ]
          )
        }}
      </p>
    }
    @if (refunded(); as count) {
      <p class="lost">
        {{
          i18n.count(
            count,
            [
              'client perd sa réservation : elle est annulée, et vous lui rendez tout ce qu’il a payé.',
              'clients perdent leur réservation : elles sont annulées, et vous leur rendez tout ce qu’ils ont payé.',
            ],
            [
              'customer loses their booking: it is cancelled, and you give back all they paid.',
              'customers lose their booking: they are cancelled, and you give back all they paid.',
            ]
          )
        }}
      </p>
    }
    <ul class="fl-lanes">
      @for (item of affected(); track item.reservation.id) {
        <li>
          <strong>{{ item.reservation.customerName }}</strong>
          {{ format.moment(item.reservation.startsAt) }} {{ t('au', 'to') }}
          {{ format.moment(item.reservation.endsAt) }}
          <select
            class="fl-input"
            #choice
            [attr.aria-label]="
              t('Nouvelle voiture pour', 'New car for') + ' ' + item.reservation.customerName
            "
            (change)="choose(item.reservation.id, choice.value)"
          >
            @for (car of item.options; track car.vehicleId) {
              <option
                [value]="car.vehicleId"
                [selected]="car.vehicleId === chosen(item.reservation.id)"
              >
                {{ car.name }} ({{ car.plate }}),
                {{
                  car.className === item.reservation.className
                    ? t('même catégorie', 'same class')
                    : car.className
                }}, {{ labels.gearbox(car.gearbox) }}
              </option>
            }
            <option value="" [selected]="!chosen(item.reservation.id)">
              {{ t('Annuler et tout lui rendre', 'Cancel and give it all back') }}
            </option>
          </select>
          @if (!item.options.length) {
            <span class="fl-quiet">{{
              t('Aucune voiture libre à ces dates.', 'No car free for these dates.')
            }}</span>
          }
        </li>
      }
    </ul>
    @if (twice()) {
      <p class="fl-error" role="alert">
        {{ twice() }}
        {{
          t(
            'ne peut pas servir deux clients aux mêmes dates.',
            'cannot serve two customers on the same dates.'
          )
        }}
      </p>
    }
  `,
  styles: `
    strong {
      display: block;
      font-size: 17px;
    }
    select {
      margin-top: 8px;
    }
    .lost {
      color: var(--fl-stop);
      font-weight: 600;
    }
  `,
})
export class Affected {
  protected readonly i18n = inject(I18n);
  protected readonly t = this.i18n.t;
  protected readonly format = inject(Format);
  protected readonly labels = inject(Labels);
  /** Empty at first: the panel reads the counts below before the list is bound. */
  readonly affected = input<AffectedReservation[]>([]);
  readonly resolutions = model<Resolution[]>([]);

  /** What the button is about to do, so that it never promises a car to someone who gets their money back. */
  readonly refunded = computed(
    () => this.affected().filter((item) => !this.chosen(item.reservation.id)).length,
  );
  readonly moved = computed(() => this.affected().length - this.refunded());

  /** The name of a car given to two people at once: the server would refuse it, the page says it first. */
  readonly twice = computed(() => {
    const kept: { car: string; from: number; to: number }[] = [];
    for (const { reservation, options } of this.affected()) {
      const car = this.chosen(reservation.id);
      const [from, to] = [Date.parse(reservation.startsAt), Date.parse(reservation.endsAt)];
      if (car && kept.some((other) => other.car === car && other.from < to && from < other.to))
        return options.find((option) => option.vehicleId === car)?.name ?? '';
      if (car) kept.push({ car, from, to });
    }
    return '';
  });

  constructor() {
    effect(() =>
      this.resolutions.set(
        this.affected().map((item) => ({
          reservationId: item.reservation.id,
          vehicleId: item.proposedVehicleId,
        })),
      ),
    );
  }

  protected chosen = (reservation: string) =>
    this.resolutions().find((row) => row.reservationId === reservation)?.vehicleId ?? null;

  protected choose(reservationId: string, vehicle: string): void {
    this.resolutions.update((rows) =>
      rows.map((row) =>
        row.reservationId === reservationId ? { reservationId, vehicleId: vehicle || null } : row,
      ),
    );
  }
}
