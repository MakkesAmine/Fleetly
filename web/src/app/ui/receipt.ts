import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  input,
  linkedSignal,
  signal,
} from '@angular/core';
import type { PaymentInput, PaymentMethod } from '../core/api.types';
import { Format } from '../core/format';
import { I18n } from '../core/i18n';
import { keysOf, Labels } from '../core/labels';
import { MoneyField } from './money-field';

/**
 * Money that changes hands now, in front of the employee. Nothing is written until the box is ticked: the page reads
 * payment(), empty until then.
 */
@Component({
  selector: 'fl-receipt',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MoneyField],
  template: `
    @if (!always()) {
      <label class="fl-check">
        <input #box type="checkbox" [checked]="ticked()" (change)="ticked.set(box.checked)" />
        <span>{{ t('J’ai reçu', 'I received') }} {{ format.money(amount()) }}</span>
      </label>
    }
    @if (always() || ticked()) {
      @if (partial()) {
        <fl-money-field [label]="t('Montant', 'Amount')" [(millimes)]="amount" [max]="due()" />
      }
      <div
        class="fl-row"
        role="group"
        [attr.aria-label]="t('Moyen de paiement', 'Means of payment')"
      >
        @for (key of methods; track key) {
          <button
            type="button"
            class="fl-chip"
            [attr.aria-pressed]="method() === key"
            (click)="method.set(key)"
          >
            {{ labels.method(key) }}
          </button>
        }
      </div>
      @if (method() !== 'Cash') {
        <label class="fl-label">
          {{ t('Référence (facultatif)', 'Reference (optional)') }}
          <input
            #words
            class="fl-input"
            type="text"
            maxlength="60"
            [value]="reference()"
            [placeholder]="hint()"
            (input)="reference.set(words.value)"
          />
        </label>
      }
    }
  `,
  styles: `
    :host {
      display: grid;
      gap: 12px;
    }
  `,
})
export class Receipt {
  protected readonly t = inject(I18n).t;
  protected readonly format = inject(Format);
  protected readonly labels = inject(Labels);
  protected readonly methods = keysOf.methods;

  readonly due = input.required<number>();
  /** What this customer was going to pay, when it is less than the whole. */
  readonly expected = input<number>();
  /** The customer may pay a part only. */
  readonly partial = input(false);
  /** In a window opened for this payment, the box would say it twice. */
  readonly always = input(false);
  readonly first = input<PaymentMethod>('Cash');
  readonly known = input('');

  protected readonly ticked = signal(false);
  protected readonly amount = linkedSignal(() => this.expected() ?? this.due());
  protected readonly method = linkedSignal(() => this.first());
  protected readonly reference = linkedSignal(() => this.known());
  protected readonly hint = computed(() =>
    this.method() === 'Cheque'
      ? this.t('Numéro du chèque', 'Number of the cheque')
      : this.method() === 'Card'
        ? this.t('Numéro du ticket', 'Number of the slip')
        : this.t('Référence du virement', 'Reference of the transfer'),
  );

  readonly payment = computed<PaymentInput | null>(() =>
    (this.always() || this.ticked()) && this.amount() > 0
      ? {
          amountMillimes: this.amount(),
          method: this.method(),
          reference: this.method() === 'Cash' ? '' : this.reference().trim(),
        }
      : null,
  );
}
