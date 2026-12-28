import { ChangeDetectionStrategy, Component, computed, inject, input, model } from '@angular/core';
import { I18n } from '../core/i18n';

/** Typed in dinars, kept in millimes: whole numbers, never a rounding surprise. */
@Component({
  selector: 'fl-money-field',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <label class="fl-label">
      {{ label() }} ({{ t('en dinars', 'in dinars') }})
      <input
        #box
        class="fl-input"
        type="number"
        inputmode="decimal"
        min="0"
        step="any"
        [max]="max() / 1000"
        [value]="dinars()"
        (input)="read(box.valueAsNumber)"
      />
    </label>
  `,
})
export class MoneyField {
  protected readonly t = inject(I18n).t;
  readonly label = input.required<string>();
  readonly millimes = model.required<number>();
  readonly max = input(1_000_000_000);
  protected readonly dinars = computed(() => this.millimes() / 1000);

  protected read(dinars: number): void {
    this.millimes.set(
      Number.isFinite(dinars) ? Math.min(this.max(), Math.max(0, Math.round(dinars * 1000))) : 0,
    );
  }
}
