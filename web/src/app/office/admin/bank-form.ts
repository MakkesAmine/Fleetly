import {
  ChangeDetectionStrategy,
  Component,
  inject,
  input,
  linkedSignal,
  output,
  signal,
} from '@angular/core';
import { form, FormField, FormRoot, maxLength, required } from '@angular/forms/signals';
import { MatButton } from '@angular/material/button';
import { Api } from '../../core/api';
import type { BankDto } from '../../core/api.types';
import { explain } from '../../core/errors';
import { I18n } from '../../core/i18n';
import { Ask } from '../../ui/ask';
import { spaced } from '../../ui/bank-lines';
import { Field } from '../../ui/field';
import { Say } from '../../ui/say';
import { Office } from '../office';

/** The account where customers send their transfers. Without it, they only pay at the agency. */
@Component({
  selector: 'fl-bank-form',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Field, FormField, FormRoot, MatButton],
  template: `
    <h2>{{ t('Compte bancaire', 'Bank account') }}</h2>
    <p class="fl-quiet">
      {{
        t(
          'Vos clients y font leurs virements. Il n’est montré qu’à un client qui a une réservation à payer. Sans RIB, ils paient seulement à l’agence.',
          'Your customers send their transfers there. It is shown only to a customer with a reservation to pay. Without it, they only pay at the agency.'
        )
      }}
    </p>
    <form [formRoot]="entry">
      <div class="fl-form">
        <fl-field
          [label]="t('RIB, 20 chiffres', 'Account number (RIB), 20 digits')"
          [of]="entry.rib"
        >
          <input
            class="fl-input fl-num"
            type="text"
            inputmode="numeric"
            autocomplete="off"
            [formField]="entry.rib"
          />
        </fl-field>
        <fl-field [label]="t('Banque', 'Bank')" [of]="entry.bankName">
          <input class="fl-input" type="text" [formField]="entry.bankName" />
        </fl-field>
        <fl-field [label]="t('Titulaire', 'Holder')" [of]="entry.holder">
          <input class="fl-input" type="text" [formField]="entry.holder" />
        </fl-field>
      </div>
      @if (bank(); as saved) {
        <p class="fl-quiet">IBAN {{ saved.iban }}</p>
      }
      @if (failure()) {
        <p class="fl-error" role="alert">{{ failure() }}</p>
      }
      <div class="fl-row">
        <button matButton="filled" type="submit" [disabled]="entry().submitting()">
          {{ t('Enregistrer le compte', 'Save the account') }}
        </button>
        @if (bank()) {
          <button matButton type="button" (click)="remove()">
            {{ t('Ne plus accepter de virement', 'Stop taking transfers') }}
          </button>
        }
      </div>
    </form>
  `,
  styles: `
    h2 {
      margin-bottom: 8px;
      font-size: 22px;
    }
    form {
      display: grid;
      gap: 12px;
      margin-top: 14px;
    }
  `,
})
export class BankForm {
  private readonly i18n = inject(I18n);
  private readonly api = inject(Api);
  private readonly ask = inject(Ask);
  private readonly say = inject(Say);
  private readonly office = inject(Office);
  protected readonly t = this.i18n.t;
  readonly bank = input.required<BankDto | null>();
  readonly changed = output<void>();
  protected readonly failure = signal('');

  protected readonly entry = form(
    linkedSignal(() => ({
      rib: this.bank() ? spaced(this.bank()!.rib) : '',
      bankName: this.bank()?.bankName ?? '',
      holder: this.bank()?.holder ?? this.office.agency.profile()?.legalName ?? '',
    })),
    (path) => {
      required(path.rib);
      required(path.bankName);
      required(path.holder);
      maxLength(path.rib, 30);
      maxLength(path.bankName, 80);
      maxLength(path.holder, 120);
    },
    {
      submission: {
        action: async (field) => {
          this.failure.set('');
          try {
            await this.api.put(this.office.api('bank'), field().value());
            this.say.done(
              this.t(
                'Compte enregistré. Les virements sont acceptés.',
                'Account saved. Transfers are accepted.',
              ),
            );
            this.changed.emit();
          } catch (error) {
            this.failure.set(explain(error, this.i18n));
          }
        },
      },
    },
  );

  protected async remove(): Promise<void> {
    const yes = await this.ask.confirm({
      title: this.t('Ne plus accepter de virement ?', 'Stop taking transfers?'),
      text: this.t(
        'Le RIB est retiré. Les prochains clients paieront à l’agence.',
        'The account is removed. The next customers will pay at the agency.',
      ),
      yes: this.t('Retirer le compte', 'Remove the account'),
      serious: true,
    });
    if (
      yes &&
      (await this.say.after(
        this.api.delete(this.office.api('bank')),
        this.t('Compte retiré.', 'Account removed.'),
      ))
    )
      this.changed.emit();
  }
}
