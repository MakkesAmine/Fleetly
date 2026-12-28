import { ChangeDetectionStrategy, Component, inject, output, signal } from '@angular/core';
import { form, FormField, FormRoot, required } from '@angular/forms/signals';
import { MatButton } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { explain } from '../core/errors';
import { I18n } from '../core/i18n';
import { Session } from '../core/session';
import { Field } from '../ui/field';

@Component({
  selector: 'fl-sign-in-form',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Field, FormField, FormRoot, MatButton, RouterLink],
  template: `
    <form [formRoot]="entry">
      <fl-field [label]="t('Adresse e-mail', 'Email address')" [of]="entry.email">
        <input class="fl-input" type="email" autocomplete="username" [formField]="entry.email" />
      </fl-field>
      <fl-field [label]="t('Mot de passe', 'Password')" [of]="entry.password">
        <input
          class="fl-input"
          type="password"
          autocomplete="current-password"
          [formField]="entry.password"
        />
      </fl-field>
      @if (failure()) {
        <p class="fl-error" role="alert">{{ failure() }}</p>
      }
      <div class="fl-row">
        <button matButton="filled" type="submit" [disabled]="entry().submitting()">
          {{ t('Se connecter', 'Sign in') }}
        </button>
        <a
          class="fl-link"
          routerLink="/forgot-password"
          [queryParams]="{ email: entry.email().value().trim() || null }"
          >{{ t('Mot de passe oublié ?', 'Forgot your password?') }}</a
        >
      </div>
    </form>
  `,
  styles: `
    form {
      display: grid;
      gap: 6px;
    }
    .fl-row {
      margin-top: 6px;
    }
  `,
})
export class SignInForm {
  private readonly i18n = inject(I18n);
  private readonly session = inject(Session);
  protected readonly t = this.i18n.t;
  readonly done = output<void>();
  protected readonly failure = signal('');

  protected readonly entry = form(
    signal({ email: '', password: '' }),
    (path) => {
      required(path.email);
      required(path.password);
    },
    {
      submission: {
        action: async (field) => {
          this.failure.set('');
          const { email, password } = field().value();
          try {
            await this.session.signIn(email.trim(), password);
            this.done.emit();
          } catch (error) {
            this.failure.set(explain(error, this.i18n));
          }
        },
      },
    },
  );
}
