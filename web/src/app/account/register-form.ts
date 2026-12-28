import {
  ChangeDetectionStrategy,
  Component,
  inject,
  input,
  linkedSignal,
  output,
  signal,
} from '@angular/core';
import {
  email,
  form,
  FormField,
  FormRoot,
  minLength,
  readonly,
  required,
} from '@angular/forms/signals';
import { MatButton } from '@angular/material/button';
import { explain } from '../core/errors';
import { I18n } from '../core/i18n';
import { Session } from '../core/session';
import { Field } from '../ui/field';

@Component({
  selector: 'fl-register-form',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Field, FormField, FormRoot, MatButton],
  template: `
    <form [formRoot]="entry">
      <fl-field [label]="t('Prénom et nom', 'Full name')" [of]="entry.fullName">
        <input class="fl-input" type="text" autocomplete="name" [formField]="entry.fullName" />
      </fl-field>
      <fl-field [label]="t('Adresse e-mail', 'Email address')" [of]="entry.email">
        <input class="fl-input" type="email" autocomplete="username" [formField]="entry.email" />
      </fl-field>
      <fl-field
        [label]="t('Mot de passe', 'Password')"
        [of]="entry.password"
        [hint]="t('10 caractères au moins.', 'At least 10 characters.')"
      >
        <input
          class="fl-input"
          type="password"
          autocomplete="new-password"
          [formField]="entry.password"
        />
      </fl-field>
      @if (failure()) {
        <p class="fl-error" role="alert">{{ failure() }}</p>
      }
      <button matButton="filled" type="submit" [disabled]="entry().submitting()">
        {{ t('Créer mon compte', 'Create my account') }}
      </button>
    </form>
  `,
  styles: `
    form {
      display: grid;
      gap: 6px;
    }
    button {
      justify-self: start;
      margin-top: 6px;
    }
  `,
})
export class RegisterForm {
  private readonly i18n = inject(I18n);
  private readonly session = inject(Session);
  protected readonly t = this.i18n.t;
  /** Set by an invitation: it is tied to one address. */
  readonly address = input('');
  readonly done = output<void>();
  protected readonly failure = signal('');

  protected readonly entry = form(
    linkedSignal(() => ({ fullName: '', email: this.address(), password: '' })),
    (path) => {
      required(path.fullName);
      required(path.email);
      email(path.email);
      readonly(path.email, () => !!this.address());
      required(path.password);
      minLength(path.password, 10);
    },
    {
      submission: {
        action: async (field) => {
          this.failure.set('');
          try {
            await this.session.register(field().value());
            this.done.emit();
          } catch (error) {
            this.failure.set(explain(error, this.i18n));
          }
        },
      },
    },
  );
}
