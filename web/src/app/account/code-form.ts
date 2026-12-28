import { ChangeDetectionStrategy, Component, inject, output, signal } from '@angular/core';
import { form, FormField, FormRoot, maxLength, pattern, required } from '@angular/forms/signals';
import { MatButton } from '@angular/material/button';
import { explain } from '../core/errors';
import { I18n } from '../core/i18n';
import { Session } from '../core/session';
import { Field } from '../ui/field';

/** The six digits sent by e-mail: they prove that the address belongs to this person. */
@Component({
  selector: 'fl-code-form',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Field, FormField, FormRoot, MatButton],
  template: `
    <p>
      {{ t('Un code à 6 chiffres est envoyé à', 'A code of 6 digits is sent to') }}
      <strong>{{ session.account()?.email }}</strong>.
      {{ t('Il est valable 15 minutes.', 'It is valid for 15 minutes.') }}
    </p>
    <form [formRoot]="entry">
      <fl-field [label]="t('Code reçu par e-mail', 'Code received by email')" [of]="entry.code">
        <input
          class="fl-input fl-num"
          type="text"
          inputmode="numeric"
          autocomplete="one-time-code"
          [formField]="entry.code"
        />
      </fl-field>
      @if (failure()) {
        <p class="fl-error" role="alert">{{ failure() }}</p>
      }
      <div class="fl-row">
        <button matButton="filled" type="submit" [disabled]="entry().submitting()">
          {{ t('Confirmer mon adresse', 'Confirm my address') }}
        </button>
        <button type="button" class="fl-link" [disabled]="waiting()" (click)="again()">
          {{
            sent() ? t('Code envoyé', 'Code sent') : t('Envoyer un autre code', 'Send another code')
          }}
        </button>
      </div>
    </form>
  `,
  styles: `
    :host {
      display: grid;
      gap: 16px;
    }
    form {
      display: grid;
      gap: 6px;
    }
    input {
      max-width: 230px;
      font: 700 27px/1.2 var(--fl-display);
      letter-spacing: 0.22em;
    }
  `,
})
export class CodeForm {
  private readonly i18n = inject(I18n);
  protected readonly session = inject(Session);
  protected readonly t = this.i18n.t;
  readonly done = output<void>();
  protected readonly failure = signal('');
  protected readonly waiting = signal(false);
  protected readonly sent = signal(false);

  protected readonly entry = form(
    signal({ code: '' }),
    (path) => {
      required(path.code);
      maxLength(path.code, 7);
      // People often type the space that they see between two groups of digits
      pattern(path.code, /^\s*\d{3}\s?\d{3}\s*$/, {
        message: () => this.t('Six chiffres.', 'Six digits.'),
      });
    },
    {
      submission: {
        action: async (field) => {
          this.failure.set('');
          try {
            await this.session.confirm(field().value().code.replace(/\s/g, ''));
            this.done.emit();
          } catch (error) {
            this.failure.set(explain(error, this.i18n));
          }
        },
      },
    },
  );

  protected async again(): Promise<void> {
    this.waiting.set(true);
    this.failure.set('');
    try {
      await this.session.sendCode();
      this.sent.set(true);
      setTimeout(() => (this.sent.set(false), this.waiting.set(false)), 60_000);
    } catch (error) {
      this.waiting.set(false);
      this.failure.set(explain(error, this.i18n));
    }
  }
}
