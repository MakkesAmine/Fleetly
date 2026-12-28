import { httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { Api, kept } from '../../core/api';
import type { CustomerDetail } from '../../core/api.types';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { Labels } from '../../core/labels';
import { pageTitle } from '../../core/page-title';
import { Ask } from '../../ui/ask';
import { Say } from '../../ui/say';
import { Office } from '../office';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButton, RouterLink],
  template: `
    @if (detail(); as d) {
      @let c = d.customer;
      <div class="fl-page-head">
        <div>
          <h1>{{ c.fullName }}</h1>
          <p>
            {{
              d.anonymized
                ? t(
                    'Fiche effacée à la demande du client.',
                    "Record erased at the customer's request."
                  )
                : c.city
            }}
          </p>
        </div>
        @if (office.admin() && !d.anonymized) {
          <button matButton="outlined" (click)="erase(d)">
            {{ t('Effacer ses données', 'Erase their data') }}
          </button>
        }
      </div>
      @if (!d.anonymized) {
        <dl class="fl-facts">
          <dt>{{ t('Téléphone', 'Phone') }}</dt>
          <dd>{{ c.phone }}</dd>
          <dt>E-mail</dt>
          <dd>{{ c.email }}</dd>
          <dt>{{ t('Adresse', 'Address') }}</dt>
          <dd>{{ c.address }}, {{ c.city }}</dd>
          <dt>{{ t('Permis', 'Licence') }}</dt>
          <dd>
            {{
              c.licenseIssuedOn
                ? c.licenseNumber + t(', du ', ', issued on ') + format.shortDay(c.licenseIssuedOn)
                : c.licenseNumber
            }}
          </dd>
          <dt>{{ t('Date de naissance', 'Date of birth') }}</dt>
          <dd>{{ c.birthDate ? format.shortDay(c.birthDate) : '' }}</dd>
        </dl>
      }
      <h2>{{ t('Locations', 'Rentals') }}</h2>
      <div
        class="fl-table-box"
        tabindex="0"
        role="group"
        [attr.aria-label]="t('Tableau, défilable', 'Table, scrollable')"
      >
        <table class="fl-table">
          <thead>
            <tr>
              <th>{{ t('Code', 'Code') }}</th>
              <th>{{ t('Voiture', 'Car') }}</th>
              <th>{{ t('Dates', 'Dates') }}</th>
              <th>{{ t('État', 'State') }}</th>
              <th class="right">{{ t('Prix', 'Price') }}</th>
            </tr>
          </thead>
          <tbody>
            @for (r of d.reservations; track r.id) {
              <tr>
                <td>
                  <a class="fl-link" [routerLink]="office.page('reservations', r.id)">{{
                    r.code
                  }}</a>
                </td>
                <td>{{ r.vehicleName }}</td>
                <td class="fl-num">
                  {{ format.shortDay(r.startsAt) }} {{ t('au', 'to') }}
                  {{ format.shortDay(r.endsAt) }}
                </td>
                <td>
                  <span class="fl-state" [attr.data-state]="r.status">{{
                    labels.status(r.status)
                  }}</span>
                </td>
                <td class="right">{{ format.money(r.totalMillimes) }}</td>
              </tr>
            }
          </tbody>
        </table>
      </div>
    } @else {
      <div class="fl-loading"></div>
    }
  `,
  styles: `
    h2 {
      margin: 28px 0 12px;
      font-size: 22px;
    }
    dl {
      max-width: 620px;
    }
  `,
})
export default class Customer {
  private readonly api = inject(Api);
  private readonly ask = inject(Ask);
  private readonly say = inject(Say);
  protected readonly t = inject(I18n).t;
  protected readonly format = inject(Format);
  protected readonly labels = inject(Labels);
  protected readonly office = inject(Office);
  readonly id = input.required<string>();
  private readonly resource = httpResource<CustomerDetail>(() =>
    this.office.slug() ? this.office.api(`customers/${this.id()}`) : undefined,
  );
  protected readonly detail = kept(this.resource);

  constructor() {
    pageTitle(() => this.detail()?.customer.fullName ?? this.t('Client', 'Customer'));
  }

  protected async erase({ customer }: CustomerDetail): Promise<void> {
    const yes = await this.ask.confirm({
      title: `${this.t('Effacer les données de', 'Erase the data of')} ${customer.fullName} ?`,
      text: this.t(
        'Nom, adresse, téléphone et permis disparaissent de la fiche, sans retour possible. Les contrats et les factures signés restent, car la loi oblige à les garder.',
        'Name, address, phone and licence disappear from the record and cannot be recovered. Signed contracts and invoices stay, because the law requires keeping them.',
      ),
      yes: this.t('Effacer', 'Erase'),
      serious: true,
    });
    if (
      yes &&
      (await this.say.after(
        this.api.post(this.office.api(`customers/${this.id()}/anonymization`)),
        this.t('Données effacées.', 'Data erased.'),
      ))
    )
      this.resource.reload();
  }
}
