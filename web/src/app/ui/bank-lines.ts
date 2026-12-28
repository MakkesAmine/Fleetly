import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import type { BankDto } from '../core/api.types';
import { I18n } from '../core/i18n';
import { Icon } from './icon';

/** In groups of 2, 3, 13 and 2 digits, as people see it on their own papers. */
export const spaced = (rib: string) =>
  [rib.slice(0, 2), rib.slice(2, 5), rib.slice(5, 18), rib.slice(18)].join(' ');

/** The account of an agency, to copy into the application of a bank. */
@Component({
  selector: 'fl-bank-lines',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Icon],
  template: `
    @let b = bank();
    <dl class="fl-facts">
      <dt>{{ t('Titulaire', 'Holder') }}</dt>
      <dd>{{ b.holder }}</dd>
      <dt>{{ t('Banque', 'Bank') }}</dt>
      <dd>{{ b.bankName }}</dd>
      @for (
        line of [
          ['RIB', rib(b.rib), b.rib],
          ['IBAN', b.iban, b.iban],
        ];
        track line[0]
      ) {
        <dt>{{ line[0] }}</dt>
        <dd class="fl-num">
          {{ line[1] }}
          <button
            type="button"
            [attr.aria-label]="t('Copier', 'Copy') + ' ' + line[0]"
            (click)="copy(line[0], line[2])"
          >
            <fl-icon [name]="copied() === line[0] ? 'check' : 'copy'" />
          </button>
        </dd>
      }
    </dl>
    <span class="fl-visually-hidden" role="status">{{
      copied() ? copied() + ' ' + t('copié', 'copied') : ''
    }}</span>
  `,
  styles: `
    dl {
      align-items: center;
    }
    dd {
      display: flex;
      flex-wrap: wrap;
      gap: 2px 6px;
      align-items: center;
    }
    button {
      display: grid;
      place-items: center;
      width: 36px;
      height: 36px;
      padding: 0;
      border: 0;
      border-radius: 50%;
      background: none;
      color: var(--fl-petrol);
      cursor: pointer;
    }
    button:hover {
      background: var(--fl-azure-light);
    }
    fl-icon {
      width: 20px;
      height: 20px;
    }
  `,
})
export class BankLines {
  protected readonly t = inject(I18n).t;
  readonly bank = input.required<BankDto>();
  protected readonly rib = spaced;
  protected readonly copied = signal('');

  protected async copy(name: string, value: string): Promise<void> {
    await navigator.clipboard.writeText(value);
    this.copied.set(name);
    setTimeout(() => this.copied.set(''), 2500);
  }
}
