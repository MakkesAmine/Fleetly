import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import type { MonthFigures } from '../../core/api.types';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';

/** Money in and money out, month by month, on one scale that starts at zero. */
@Component({
  selector: 'fl-year-chart',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="fl-row legend">
      <span><i class="in"></i>{{ t('Recettes', 'Revenue') }}</span>
      <span><i class="out"></i>{{ t('Dépenses', 'Expenses') }}</span>
      <button type="button" class="fl-link" (click)="table.set(!table())">
        {{
          table()
            ? t('Voir le graphique', 'See the chart')
            : t('Voir les chiffres', 'See the figures')
        }}
      </button>
    </div>
    @if (table()) {
      <div
        class="fl-table-box"
        tabindex="0"
        role="group"
        [attr.aria-label]="t('Tableau, défilable', 'Table, scrollable')"
      >
        <table class="fl-table">
          <thead>
            <tr>
              <th>{{ t('Mois', 'Month') }}</th>
              <th class="right">{{ t('Recettes', 'Revenue') }}</th>
              <th class="right">{{ t('Dépenses', 'Expenses') }}</th>
              <th class="right">{{ t('Reste', 'Left') }}</th>
            </tr>
          </thead>
          <tbody>
            @for (row of months(); track row.month) {
              <tr>
                <td>{{ format.month(row.month) }}</td>
                <td class="right">{{ format.dinars(row.revenueMillimes) }}</td>
                <td class="right">{{ format.dinars(row.expensesMillimes) }}</td>
                <td class="right">
                  {{ format.dinars(row.revenueMillimes - row.expensesMillimes) }}
                </td>
              </tr>
            }
          </tbody>
        </table>
      </div>
    } @else {
      <div class="plot">
        @for (tick of ticks(); track tick) {
          <div class="tick" [style.bottom.%]="(tick / top()) * 100">
            <span>{{ format.number(tick / 1000) }}</span>
          </div>
        }
        <div class="months">
          @for (row of months(); track row.month) {
            <div
              class="month"
              role="img"
              tabindex="0"
              [attr.aria-label]="words(row)"
              (pointerenter)="over.set(row)"
              (pointerleave)="over.set(null)"
              (focus)="over.set(row)"
              (blur)="over.set(null)"
            >
              <i class="in" [style.height.%]="share(row.revenueMillimes)"></i>
              <i class="out" [style.height.%]="share(row.expensesMillimes)"></i>
              @if (over() === row) {
                <div class="tip" [class.left]="$index > months().length / 2">
                  <strong>{{ format.month(row.month) }}</strong><br />
                  {{ t('Recettes', 'Revenue') }} {{ format.dinars(row.revenueMillimes) }}<br />
                  {{ t('Dépenses', 'Expenses') }} {{ format.dinars(row.expensesMillimes) }}
                </div>
              }
            </div>
          }
        </div>
      </div>
      <div class="names" aria-hidden="true">
        @for (row of months(); track row.month) {
          <span>{{ format.shortMonth(row.month) }}</span>
        }
      </div>
    }
  `,
  styles: `
    /* The chart takes the room its card leaves */
    :host {
      display: flex;
      flex: 1;
      flex-direction: column;
      --in: #1784c4;
      --out: #d9663f;
    }
    .legend {
      gap: 6px 22px;
      margin-bottom: 18px;
      font-size: 15px;
    }
    .legend i {
      display: inline-block;
      width: 12px;
      height: 12px;
      margin-right: 7px;
      border-radius: 3px;
    }
    .legend button {
      margin-left: auto;
    }
    .in {
      background: var(--in);
    }
    .out {
      background: var(--out);
    }
    .plot {
      position: relative;
      flex: 1;
      min-height: 210px;
      margin-left: 58px;
    }
    .tick {
      position: absolute;
      right: 0;
      left: 0;
      height: 1px;
      background: #e1eaed;
    }
    .tick span {
      position: absolute;
      right: calc(100% + 10px);
      color: var(--fl-grey);
      font-size: 13px;
      font-variant-numeric: tabular-nums;
      line-height: 1;
      translate: 0 -50%;
    }
    .months,
    .names {
      display: grid;
      grid-auto-columns: minmax(0, 1fr);
      grid-auto-flow: column;
    }
    .months {
      position: absolute;
      inset: 0;
    }
    .month {
      position: relative;
      display: flex;
      gap: 2px;
      align-items: flex-end;
      justify-content: center;
      border-radius: 6px;
    }
    .month:hover {
      background: var(--fl-limewash);
    }
    .month i {
      width: min(20px, 36%);
      border-radius: 4px 4px 0 0;
    }
    .tip {
      position: absolute;
      z-index: 3;
      top: 0;
      left: calc(100% + 4px);
      padding: 9px 13px;
      border-radius: 10px;
      background: var(--fl-petrol);
      color: var(--fl-white);
      font-size: 14px;
      line-height: 1.45;
      white-space: nowrap;
      pointer-events: none;
    }
    .tip.left {
      right: calc(100% + 4px);
      left: auto;
    }
    .names {
      margin: 7px 0 0 58px;
      color: var(--fl-grey);
      font-size: 13px;
      text-align: center;
    }
    @media (max-width: 620px) {
      .names span:nth-child(even) {
        visibility: hidden;
      }
    }
  `,
})
export class YearChart {
  protected readonly t = inject(I18n).t;
  protected readonly format = inject(Format);
  readonly months = input.required<MonthFigures[]>();
  protected readonly table = signal(false);
  protected readonly over = signal<MonthFigures | null>(null);

  private readonly step = computed(() => {
    const most = Math.max(
      1000,
      ...this.months().flatMap((row) => [row.revenueMillimes, row.expensesMillimes]),
    );
    const size = 10 ** Math.floor(Math.log10(most / 4));
    return [1, 2, 2.5, 5, 10].map((unit) => unit * size).find((step) => step * 4 >= most)!;
  });
  protected readonly top = computed(() => this.step() * 4);
  protected readonly ticks = computed(() => [0, 1, 2, 3, 4].map((index) => index * this.step()));
  protected share = (value: number) => (Math.max(0, value) / this.top()) * 100;
  protected words = (row: MonthFigures) =>
    `${this.format.month(row.month)}${this.t(' :', ':')} ${this.t('recettes', 'revenue')} ${this.format.dinars(row.revenueMillimes)}, ${this.t('dépenses', 'expenses')} ${this.format.dinars(row.expensesMillimes)}`;
}
