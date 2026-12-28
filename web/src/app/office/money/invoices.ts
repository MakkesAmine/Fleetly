import { httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, linkedSignal, signal } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { kept } from '../../core/api';
import type { InvoiceMonth } from '../../core/api.types';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { Labels } from '../../core/labels';
import { pageTitle } from '../../core/page-title';
import { MonthTurn } from '../../ui/month-turn';
import { Office } from '../office';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButton, MonthTurn, RouterLink],
  template: `
    <div class="fl-page-head">
      <div>
        <h1>{{ t('Factures', 'Invoices') }}</h1>
      </div>
      <fl-month-turn [(month)]="month" />
    </div>
    @if (data(); as d) {
      <div
        class="fl-table-box"
        tabindex="0"
        role="group"
        [attr.aria-label]="t('Tableau, défilable', 'Table, scrollable')"
      >
        <table class="fl-table">
          <caption>
            {{
              t('Montants en dinars', 'Amounts in dinars')
            }}
          </caption>
          <thead>
            <tr>
              <th>{{ t('Numéro', 'Number') }}</th>
              <th>{{ t('Date', 'Date') }}</th>
              <th>{{ t('Client', 'Customer') }}</th>
              <th class="right">{{ t('Hors taxe', 'Net') }}</th>
              <th class="right">{{ t('Prélèvement', 'State levy') }}</th>
              <th class="right">{{ t('TVA', 'VAT') }}</th>
              <th class="right">{{ t('Timbre', 'Stamp') }}</th>
              <th class="right">{{ t('Total', 'Total') }}</th>
            </tr>
          </thead>
          <tbody>
            @for (row of d.items; track row.id) {
              <tr>
                <td>
                  <a
                    class="fl-link"
                    [href]="office.api('files/' + row.fileId)"
                    target="_blank"
                    rel="noopener"
                    >{{ row.number }}</a><br />
                  <span class="fl-quiet">{{ labels.invoice(row.kind) }}</span>
                </td>
                <td class="fl-num">{{ format.shortDay(row.issuedAt) }}</td>
                <td>
                  {{ row.customerName }}<br /><a
                    class="fl-link"
                    [routerLink]="office.page('reservations', row.reservationId)"
                    >{{ row.reservationCode }}</a
                  >
                </td>
                <td class="right">{{ format.sum(row.netMillimes) }}</td>
                <td class="right">{{ format.sum(row.levyMillimes) }}</td>
                <td class="right">{{ format.sum(row.vatMillimes) }}</td>
                <td class="right">{{ format.sum(row.stampMillimes) }}</td>
                <td class="right">{{ format.sum(row.totalMillimes) }}</td>
              </tr>
            } @empty {
              <tr>
                <td colspan="8" class="fl-quiet">
                  {{ t('Aucune facture ce mois-ci.', 'No invoice this month.') }}
                </td>
              </tr>
            }
          </tbody>
          @if (d.items.length) {
            <tfoot>
              <tr>
                <td colspan="3">{{ t('Total du mois', 'Total of the month') }}</td>
                <td class="right">{{ format.sum(d.totals.netMillimes) }}</td>
                <td class="right">{{ format.sum(d.totals.levyMillimes) }}</td>
                <td class="right">{{ format.sum(d.totals.vatMillimes) }}</td>
                <td class="right">{{ format.sum(d.totals.stampMillimes) }}</td>
                <td class="right">{{ format.sum(d.totals.totalMillimes) }}</td>
              </tr>
            </tfoot>
          }
        </table>
      </div>
    } @else {
      <div class="fl-loading"></div>
    }
    @if (office.admin()) {
      <section class="fl-sheet fl-stack">
        <h2>{{ t('Registre des locations', 'Register of rentals') }}</h2>
        <p>
          {{
            t(
              'Pour une autorité ou un comptable : une ligne par location, avec le client et la voiture. Chaque export est écrit dans le journal.',
              'For an authority or an accountant: one line per rental, with the customer and the car. Each export is written in the journal.'
            )
          }}
        </p>
        <div class="fl-row">
          <label class="fl-label"
            >{{ t('Du', 'From')
            }}<input #a class="fl-input" type="date" [value]="from()" (change)="from.set(a.value)"
          /></label>
          <label class="fl-label"
            >{{ t('Au', 'To')
            }}<input #b class="fl-input" type="date" [value]="to()" (change)="to.set(b.value)"
          /></label>
          <a
            matButton="outlined"
            [href]="office.api('register') + '?from=' + from() + '&to=' + to()"
            download
            >{{ t('Télécharger (CSV)', 'Download (CSV)') }}</a
          >
        </div>
      </section>
    }
  `,
  styles: `
    section {
      margin-top: 28px;
    }
    .fl-row {
      align-items: flex-end;
    }
    caption {
      padding: 12px 14px 0;
      color: var(--fl-grey);
      font-size: 14px;
      text-align: left;
    }
    td a {
      white-space: nowrap;
    }
  `,
})
export default class Invoices {
  protected readonly t = inject(I18n).t;
  protected readonly format = inject(Format);
  protected readonly labels = inject(Labels);
  protected readonly office = inject(Office);
  protected readonly month = signal(this.format.today().slice(0, 7));
  protected readonly data = kept(
    httpResource<InvoiceMonth>(() =>
      this.office.slug()
        ? { url: this.office.api('invoices'), params: { month: this.month() } }
        : undefined,
    ),
  );
  protected readonly from = linkedSignal(() => `${this.month()}-01`);
  protected readonly to = linkedSignal(() => {
    const [year, month] = this.month().split('-').map(Number);
    return new Date(Date.UTC(year, month, 0)).toISOString().slice(0, 10);
  });

  constructor() {
    pageTitle(() => this.t('Factures', 'Invoices'));
  }
}
