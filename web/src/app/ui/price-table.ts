import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import type { PriceQuote } from '../core/api.types';
import { Format } from '../core/format';
import { I18n } from '../core/i18n';

/** The whole price, line by line: nothing is added later. */
@Component({
  selector: 'fl-price-table',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <table class="fl-sum">
      <tbody>
        @for (rate of quote().rates; track $index) {
          <tr>
            <td>
              {{ t('Location', 'Rental') }}, {{ days(rate.days) }} {{ t('à', 'at') }}
              {{ format.money(rate.dailyRateMillimes) }}
            </td>
            <td>{{ format.money(rate.netMillimes) }}</td>
          </tr>
        }
        <tr>
          <td>
            {{ t("Prélèvement de l'État", 'State levy') }},
            {{ format.money(quote().levyPerDayMillimes) }} {{ t('par jour', 'per day') }}
          </td>
          <td>{{ format.money(quote().levyMillimes) }}</td>
        </tr>
        <tr>
          <td>{{ t('TVA', 'VAT') }} {{ format.percent(quote().vatRateBp / 10000) }}</td>
          <td>{{ format.money(quote().vatMillimes) }}</td>
        </tr>
        <tr>
          <td>{{ t('Timbre de la facture', 'Stamp duty') }}</td>
          <td>{{ format.money(quote().stampMillimes) }}</td>
        </tr>
        <tr class="total">
          <td>{{ total() || t('Total à payer', 'Total to pay') }}</td>
          <td>{{ format.money(quote().totalMillimes) }}</td>
        </tr>
      </tbody>
    </table>
  `,
})
export class PriceTable {
  private readonly i18n = inject(I18n);
  protected readonly t = this.i18n.t;
  protected readonly format = inject(Format);
  readonly quote = input.required<PriceQuote>();
  readonly total = input('');
  protected readonly days = (count: number) =>
    this.i18n.count(count, ['jour', 'jours'], ['day', 'days']);
}
