import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

export interface BarRow {
  name: string;
  value: number;
  words: string;
}

/** Quantities side by side, longest line for the largest. Every value is written: no scale to read. */
@Component({
  selector: 'fl-bars',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <dl>
      @for (row of rows(); track row.name) {
        <dt>{{ row.name }}</dt>
        <dd>
          <i [style.width.%]="(row.value / most()) * 100"></i><span>{{ row.words }}</span>
        </dd>
      }
    </dl>
  `,
  styles: `
    dl {
      display: grid;
      grid-template-columns: auto minmax(0, 1fr);
      gap: 10px 16px;
      align-items: center;
      margin: 0;
    }
    dd {
      display: flex;
      gap: 10px;
      align-items: center;
      margin: 0;
      padding-right: 96px;
    }
    i {
      flex: none;
      height: 16px;
      min-width: 2px;
      border-radius: 0 4px 4px 0;
      background: #1784c4;
    }
    span {
      font-variant-numeric: tabular-nums;
      font-weight: 600;
      white-space: nowrap;
    }
  `,
})
export class Bars {
  readonly rows = input.required<BarRow[]>();
  /** The value of a full line. By default, the largest one. */
  readonly full = input<number>();
  protected readonly most = computed(
    () => this.full() ?? Math.max(1, ...this.rows().map((row) => row.value)),
  );
}
