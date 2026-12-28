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
import { RouterLink } from '@angular/router';
import { Api, kept } from '../../core/api';
import type { BookingKind, ImpactPreview, Resolution } from '../../core/api.types';
import { explain } from '../../core/errors';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { addDays, localDay, toInstant } from '../../core/zoned';
import { MomentField } from '../../ui/moment-field';
import { CarBrief, PanelFrame } from '../../ui/panel-frame';
import { Office } from '../office';
import { Affected } from './affected';

export interface BlockRequestData {
  vehicleId: string;
  car: CarBrief;
  kind: Exclude<BookingKind, 'Rental'>;
  title?: string;
  damageCaseId?: string;
}

/** A car leaves the calendar for a while: the page shows at once who was waiting for it, and with what to replace it. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Affected, MatButton, MatDialogClose, MomentField, PanelFrame, RouterLink],
  template: `
    <fl-panel-frame
      [heading]="
        kind() === 'Damage'
          ? t('Voiture en panne', 'Car broken down')
          : t('Envoyer à l’atelier', 'Send to the workshop')
      "
      [car]="data.car"
    >
      <div class="fl-row" role="group" [attr.aria-label]="t('Motif', 'Reason')">
        <button
          type="button"
          class="fl-chip"
          [attr.aria-pressed]="kind() === 'Damage'"
          (click)="kind.set('Damage')"
        >
          {{ t('Panne ou dégât', 'Breakdown or damage') }}
        </button>
        <button
          type="button"
          class="fl-chip"
          [attr.aria-pressed]="kind() === 'Maintenance'"
          (click)="kind.set('Maintenance')"
        >
          {{ t('Entretien', 'Maintenance') }}
        </button>
      </div>
      <label class="fl-label">
        {{ t('Ce qui se passe', 'What is happening') }}
        <input
          #words
          class="fl-input"
          type="text"
          maxlength="120"
          [value]="title()"
          (input)="title.set(words.value)"
        />
      </label>
      <div class="fl-form">
        <fl-moment-field
          [label]="t('Immobilisée à partir du', 'Off the road from')"
          [(value)]="from"
        />
        <fl-moment-field [label]="t('Prête le', 'Ready on')" [(value)]="to" />
      </div>

      @if (impact.error()) {
        <p class="fl-error" role="alert">{{ failure() }}</p>
      } @else if (preview(); as seen) {
        @if (seen.onTheRoad; as road) {
          <div class="fl-notice">
            <p>
              {{ t('La voiture est chez', 'The car is with') }}
              <strong>{{ road.customerName }}</strong> {{ t("jusqu'au", 'until') }}
              {{ format.moment(road.endsAt) }}.
            </p>
            <p class="fl-row">
              <button type="button" class="fl-link" (click)="from.set(road.endsAt)">
                {{ t('Bloquer à partir de ce retour', 'Block from that return') }}
              </button>
              <a
                class="fl-link"
                mat-dialog-close
                [routerLink]="office.page('reservations', road.id)"
                [queryParams]="{ change: 'car' }"
                >{{ t('Lui donner une autre voiture', 'Give them another car') }}</a
              >
            </p>
          </div>
        }
        @if (seen.alreadyBlocked; as stay) {
          <div class="fl-notice">
            <p>
              {{ t('Déjà immobilisée jusqu’au', 'Already off the road until') }}
              <strong>{{ format.moment(stay.to) }}</strong>{{
                stay.title ? ', ' + stay.title : ''
              }}.
              {{
                t(
                  'Cette date se change depuis sa ligne du calendrier.',
                  'That date is changed from its line in the calendar.'
                )
              }}
            </p>
            <button type="button" class="fl-link" (click)="from.set(stay.to)">
              {{ t('Bloquer à partir de cette date', 'Block from that date') }}
            </button>
          </div>
        }
        <fl-affected [affected]="seen.affected" [(resolutions)]="resolutions" />
        @if (!seen.affected.length && !seen.onTheRoad && !seen.alreadyBlocked) {
          <p class="fl-quiet">
            {{ t("Aucune réservation n'est touchée.", 'No reservation is affected.') }}
          </p>
        }
        @if (refusal()) {
          <p class="fl-error" role="alert">{{ refusal() }}</p>
        }
      } @else {
        <div class="fl-loading"></div>
      }
      <ng-container ngProjectAs="[foot]">
        <button
          matButton="filled"
          [class.fl-stop-button]="kind() === 'Damage'"
          [disabled]="!ready()"
          (click)="block()"
        >
          {{ doing() }}
        </button>
        <button matButton mat-dialog-close>{{ t('Revenir', 'Go back') }}</button>
      </ng-container>
    </fl-panel-frame>
  `,
})
export class BlockPanel {
  private readonly api = inject(Api);
  private readonly i18n = inject(I18n);
  private readonly dialog = inject<MatDialogRef<BlockPanel, string>>(MatDialogRef);
  protected readonly t = this.i18n.t;
  protected readonly format = inject(Format);
  protected readonly office = inject(Office);
  protected readonly data = inject<BlockRequestData>(MAT_DIALOG_DATA);

  protected readonly kind = signal(this.data.kind);
  protected readonly title = signal(
    this.data.title ??
      (this.data.kind === 'Damage'
        ? this.t('Panne', 'Breakdown')
        : this.t('Entretien', 'Maintenance')),
  );
  protected readonly from = signal(new Date().toISOString());
  protected readonly to = signal(
    toInstant(
      addDays(localDay(new Date(), this.format.zone()), this.data.kind === 'Damage' ? 7 : 1),
      '18:00',
      this.format.zone(),
    ),
  );
  protected readonly resolutions = signal<Resolution[]>([]);
  protected readonly busy = signal(false);
  protected readonly refusal = signal('');

  protected readonly impact = httpResource<ImpactPreview>(() => ({
    url: this.office.api(`vehicles/${this.data.vehicleId}/impact`),
    method: 'POST',
    body: { from: this.from(), to: this.to() },
  }));
  protected readonly preview = kept(this.impact);
  protected readonly failure = computed(() => explain(this.impact.error(), this.i18n));

  private readonly affected = viewChild(Affected);
  protected readonly ready = computed(
    () =>
      !!this.preview() &&
      !this.busy() &&
      !this.impact.isLoading() &&
      !this.impact.error() &&
      !this.preview()!.onTheRoad &&
      !this.preview()!.alreadyBlocked &&
      !this.affected()?.twice() &&
      this.title().trim().length >= 2,
  );
  /** The button says exactly what happens to the customers who were waiting. */
  protected readonly doing = computed(() => {
    const [moved, refunded] = [this.affected()?.moved(), this.affected()?.refunded()];
    if (moved && refunded) return this.t('Bloquer, replacer et annuler', 'Block, move and cancel');
    if (moved) return this.t('Bloquer et changer de voiture', 'Block and change the car');
    if (refunded) return this.t('Bloquer et annuler', 'Block and cancel');
    return this.t('Bloquer la voiture', 'Block the car');
  });

  protected async block(): Promise<void> {
    const affected = this.preview()!.affected.length;
    this.busy.set(true);
    this.refusal.set('');
    try {
      await this.api.post(this.office.api(`vehicles/${this.data.vehicleId}/blocks`), {
        kind: this.kind(),
        from: this.from(),
        to: this.to(),
        title: this.title().trim(),
        damageCaseId: this.data.damageCaseId ?? null,
        resolutions: this.resolutions(),
      });
      const moved = this.resolutions().filter((row) => row.vehicleId).length;
      const refunded = affected - moved;
      this.dialog.close(
        [
          `${this.data.car.name} ${this.t('est bloquée.', 'is blocked.')}`,
          moved
            ? this.i18n.count(
                moved,
                ['client replacé, prix inchangé.', 'clients replacés, prix inchangés.'],
                ['customer moved, same price.', 'customers moved, same prices.'],
              )
            : '',
          refunded
            ? this.i18n.count(
                refunded,
                [
                  'réservation annulée : somme à rendre dans Paiements.',
                  'réservations annulées : sommes à rendre dans Paiements.',
                ],
                [
                  'reservation cancelled: money to give back in Payments.',
                  'reservations cancelled: money to give back in Payments.',
                ],
              )
            : '',
        ]
          .filter(Boolean)
          .join(' '),
      );
    } catch (error) {
      this.refusal.set(explain(error, this.i18n));
      this.impact.reload();
    } finally {
      this.busy.set(false);
    }
  }
}
