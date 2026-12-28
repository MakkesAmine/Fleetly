import { httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButton } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { Api, kept } from '../core/api';
import type { AlertDto, MaintenanceTask, VehicleDocumentKind } from '../core/api.types';
import { Format } from '../core/format';
import { I18n } from '../core/i18n';
import { Labels } from '../core/labels';
import { Live } from '../core/live';
import { pageTitle } from '../core/page-title';
import { Plate } from '../ui/plate';
import { Say } from '../ui/say';
import { Office } from './office';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButton, Plate, RouterLink],
  template: `
    <div class="fl-page-head">
      <div>
        <h1>{{ t('Alertes', 'Alerts') }}</h1>
        <p>
          {{
            t(
              'Elles se ferment seules quand le problème est réglé.',
              'They close by themselves once the problem is solved.'
            )
          }}
        </p>
      </div>
      <button type="button" class="fl-chip" [attr.aria-pressed]="all()" (click)="all.set(!all())">
        {{ t('Montrer aussi les anciennes', 'Show the old ones too') }}
      </button>
    </div>
    @if (alerts(); as list) {
      <ul class="fl-lanes">
        @for (alert of list; track alert.id) {
          <li>
            <span
              class="fl-state"
              [attr.data-state]="
                alert.closedAt ? 'Closed' : alert.acknowledgedAt ? 'Soon' : 'Alert'
              "
              >{{ labels.alert(alert.kind) }}</span
            >
            <span>
              <a class="fl-link" [routerLink]="office.page('fleet', alert.vehicleId)">{{
                alert.vehicleName
              }}</a>
              <fl-plate [plate]="alert.plate" /><br />
              {{ detail(alert) }}
            </span>
            <span class="fl-quiet">{{ format.moment(alert.openedAt) }}</span>
            @if (!alert.closedAt && !alert.acknowledgedAt) {
              <button matButton="outlined" (click)="see(alert)">{{ t("C'est vu", 'Seen') }}</button>
            }
          </li>
        } @empty {
          <li class="fl-empty">{{ t('Aucune alerte. Tout roule.', 'No alert. All is well.') }}</li>
        }
      </ul>
    } @else {
      <div class="fl-loading"></div>
    }
  `,
  styles: `
    li:not(.fl-empty) {
      display: grid;
      grid-template-columns: minmax(230px, 1fr) minmax(0, 1.6fr) 170px 120px;
      gap: 8px 22px;
      align-items: center;
    }
    button {
      justify-self: end;
    }
    @media (max-width: 820px) {
      li:not(.fl-empty) {
        grid-template-columns: 1fr;
      }
      button {
        justify-self: start;
      }
      .fl-state {
        white-space: normal;
      }
    }
  `,
})
export default class Alerts {
  private readonly api = inject(Api);
  private readonly say = inject(Say);
  protected readonly t = inject(I18n).t;
  protected readonly format = inject(Format);
  protected readonly labels = inject(Labels);
  protected readonly office = inject(Office);
  protected readonly all = signal(false);
  private readonly resource = httpResource<AlertDto[]>(() =>
    this.office.slug()
      ? { url: this.office.api('alerts'), params: { all: this.all() } }
      : undefined,
  );
  protected readonly alerts = kept(this.resource);

  constructor() {
    pageTitle(() => this.t('Alertes', 'Alerts'));
    inject(Live)
      .alerts.pipe(takeUntilDestroyed())
      .subscribe(() => this.resource.reload());
  }

  protected detail(alert: AlertDto): string {
    const details = alert.details as Record<string, string>;
    switch (alert.kind) {
      case 'Speed':
        return `${details['speed']} km/h, ${this.t('limite', 'limit')} ${details['limit']} km/h`;
      case 'Idle':
        return `${this.t('Arrêtée depuis plus de', 'Stopped for more than')} ${details['minutes']} min`;
      case 'Geofence':
        return this.t(
          'La voiture a quitté la zone autorisée par le contrat.',
          'The car has left the area allowed by the contract.',
        );
      case 'DocumentExpiry':
        return `${this.labels.paper(details['what'] as VehicleDocumentKind)} ${this.t('expire le', 'expires on')} ${this.format.day(details['on'])}`;
      case 'EndOfOperation':
        return `${this.t('Dernier jour de location', 'Last rental day')}${this.t(' :', ':')} ${this.format.day(details['on'])}`;
      case 'MaintenanceDue': {
        const task = this.labels.task(alert.subject.split('|')[0] as MaintenanceTask);
        return `${task}${this.t(' :', ':')} ${alert.subject.endsWith('Overdue') ? this.t('dépassé', 'overdue') : this.t('à prévoir bientôt', 'due soon')}`;
      }
    }
  }

  protected async see(alert: AlertDto): Promise<void> {
    if (await this.say.after(this.api.post(this.office.api(`alerts/${alert.id}/acknowledgement`))))
      this.resource.reload();
  }
}
