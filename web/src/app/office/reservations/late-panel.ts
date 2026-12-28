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
import { Api, kept } from '../../core/api';
import type { ImpactPreview, OfficeReservationDetail, Resolution } from '../../core/api.types';
import { explain } from '../../core/errors';
import { I18n } from '../../core/i18n';
import { MomentField } from '../../ui/moment-field';
import { Affected } from '../calendar/affected';
import { carOf, PanelFrame } from '../../ui/panel-frame';
import { Office } from '../office';

/** The customer calls: they will be late. The next customers of this car are settled now, not at the last minute. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Affected, MatButton, MatDialogClose, MomentField, PanelFrame],
  template: `
    <fl-panel-frame [heading]="t('Retour en retard', 'Late return')" [car]="car">
      <p>
        {{
          t(
            'Le retard se paie au retour, selon le contrat. Ici, on protège les clients suivants.',
            'The delay is paid at the return, as the contract says. Here, the next customers are protected.'
          )
        }}
      </p>
      <fl-moment-field [label]="t('Retour attendu', 'Expected return')" [(value)]="expected" />
      @if (impact.error()) {
        <p class="fl-error" role="alert">{{ failure() }}</p>
      } @else if (preview(); as seen) {
        <fl-affected [affected]="seen.affected" [(resolutions)]="resolutions" />
        @if (!seen.affected.length) {
          <p class="fl-quiet">
            {{
              t(
                "Aucun autre client n'attend cette voiture.",
                'No other customer is waiting for this car.'
              )
            }}
          </p>
        }
        @if (refusal()) {
          <p class="fl-error" role="alert">{{ refusal() }}</p>
        }
      }
      <ng-container ngProjectAs="[foot]">
        <button matButton="filled" [disabled]="!ready()" (click)="declare()">
          {{
            affected()?.refunded()
              ? t('Enregistrer et annuler', 'Record and cancel')
              : t('Enregistrer le retard', 'Record the delay')
          }}
        </button>
        <button matButton mat-dialog-close>{{ t('Revenir', 'Go back') }}</button>
      </ng-container>
    </fl-panel-frame>
  `,
})
export class LatePanel {
  private readonly i18n = inject(I18n);
  private readonly api = inject(Api);
  private readonly office = inject(Office);
  private readonly dialog = inject(MatDialogRef);
  private readonly detail = inject<OfficeReservationDetail>(MAT_DIALOG_DATA);
  protected readonly t = this.i18n.t;

  protected readonly expected = signal(
    new Date(
      Math.max(
        Date.parse(this.detail.reservation.endsAt),
        Math.ceil(Date.now() / 1_800_000) * 1_800_000,
      ) +
        3 * 3_600_000,
    ).toISOString(),
  );
  protected readonly resolutions = signal<Resolution[]>([]);
  protected readonly busy = signal(false);
  protected readonly refusal = signal('');
  private readonly url = this.office.api(`reservations/${this.detail.reservation.id}/lateness`);
  protected readonly impact = httpResource<ImpactPreview>(() => ({
    url: `${this.url}/impact`,
    method: 'POST',
    body: { from: this.detail.reservation.endsAt, to: this.expected() },
  }));
  protected readonly preview = kept(this.impact);
  protected readonly failure = computed(() => explain(this.impact.error(), this.i18n));

  protected readonly car = carOf(this.detail.reservation);
  protected readonly affected = viewChild(Affected);
  protected readonly ready = computed(
    () =>
      !!this.preview() &&
      !this.impact.error() &&
      !this.impact.isLoading() &&
      !this.affected()?.twice() &&
      !this.busy(),
  );

  protected async declare(): Promise<void> {
    this.busy.set(true);
    try {
      await this.api.post(this.url, {
        expectedReturn: this.expected(),
        resolutions: this.resolutions(),
      });
      this.dialog.close(
        this.t(
          'Retard enregistré. Les clients suivants sont prévenus.',
          'Delay recorded. The next customers are informed.',
        ),
      );
    } catch (error) {
      this.refusal.set(explain(error, this.i18n));
      this.impact.reload();
    } finally {
      this.busy.set(false);
    }
  }
}
