import { httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, debounced, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { kept } from '../../core/api';
import type { CustomerRow } from '../../core/api.types';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { pageTitle } from '../../core/page-title';
import { Office } from '../office';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink],
  template: `
    <div class="fl-page-head">
      <div>
        <h1>{{ t('Clients', 'Customers') }}</h1>
      </div>
      <input
        class="fl-input find"
        type="search"
        #find
        (input)="search.set(find.value)"
        [placeholder]="t('Nom, e-mail ou téléphone', 'Name, email or phone')"
        [attr.aria-label]="t('Chercher un client', 'Search a customer')"
      />
    </div>
    <div
      class="fl-table-box"
      tabindex="0"
      role="group"
      [attr.aria-label]="t('Tableau, défilable', 'Table, scrollable')"
    >
      <table class="fl-table">
        <thead>
          <tr>
            <th>{{ t('Nom', 'Name') }}</th>
            <th>{{ t('Téléphone', 'Phone') }}</th>
            <th>E-mail</th>
            <th>{{ t('Ville', 'City') }}</th>
            <th class="right">{{ t('Locations', 'Rentals') }}</th>
            <th>{{ t('Dernière', 'Last one') }}</th>
          </tr>
        </thead>
        <tbody>
          @for (row of rows(); track row.id) {
            <tr>
              <td>
                <a class="fl-link" [routerLink]="office.page('customers', row.id)">{{
                  row.fullName
                }}</a>
              </td>
              <td class="fl-num">{{ row.phone }}</td>
              <td>{{ row.email }}</td>
              <td>{{ row.city }}</td>
              <td class="right">{{ row.rentals }}</td>
              <td class="fl-num">{{ row.lastRental ? format.shortDay(row.lastRental) : '' }}</td>
            </tr>
          } @empty {
            <tr>
              <td colspan="6" class="fl-quiet">
                {{
                  rows()
                    ? t('Aucun client ne correspond.', 'No customer matches.')
                    : t('Chargement…', 'Loading…')
                }}
              </td>
            </tr>
          }
        </tbody>
      </table>
    </div>
  `,
  styles: `
    .find {
      width: 320px;
    }
  `,
})
export default class Customers {
  protected readonly t = inject(I18n).t;
  protected readonly format = inject(Format);
  protected readonly office = inject(Office);
  protected readonly search = signal('');
  private readonly asked = debounced(this.search, 250);
  protected readonly rows = kept(
    httpResource<CustomerRow[]>(() => {
      if (!this.office.slug()) return undefined;
      const search = this.asked.hasValue() ? this.asked.value().trim() : '';
      return { url: this.office.api('customers'), params: { ...(search && { search }) } };
    }),
  );

  constructor() {
    pageTitle(() => this.t('Clients', 'Customers'));
  }
}
