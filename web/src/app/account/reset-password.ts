import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { form, FormField, FormRoot, minLength, required } from '@angular/forms/signals';
import { MatButton } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { explain } from '../core/errors';
import { I18n } from '../core/i18n';
import { pageTitle } from '../core/page-title';
import { Session } from '../core/session';
import { Field } from '../ui/field';
import { Door } from './door';

/** The page opened by the link of the e-mail. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Door, Field, FormField, FormRoot, MatButton, RouterLink],
  template: `
    <fl-door>
      <h1>{{ t('Nouveau mot de passe', 'New password') }}</h1>
      @if (changed()) {
        <p role="status">
          {{
            t(
              'C’est fait. Vos autres appareils sont déconnectés.',
              'Done. Your other devices are signed out.'
            )
          }}
        </p>
        <p>
          <a matButton="filled" routerLink="/sign-in">{{ t('Se connecter', 'Sign in') }}</a>
        </p>
      } @else {
        <form [formRoot]="entry">
          <fl-field
            [label]="t('Nouveau mot de passe', 'New password')"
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
            {{ t('Changer le mot de passe', 'Change the password') }}
          </button>
        </form>
        <p>
          <a class="fl-link" routerLink="/forgot-password">{{
            t('Demander un autre lien', 'Ask for another link')
          }}</a>
        </p>
      }
    </fl-door>
  `,
  styles: `
    h1 {
      font-size: clamp(30px, 3.2vw, 44px);
    }
    form {
      display: grid;
      gap: 6px;
    }
    button {
      justify-self: start;
    }
  `,
})
export default class ResetPassword {
  private readonly i18n = inject(I18n);
  private readonly session = inject(Session);
  protected readonly t = this.i18n.t;
  readonly token = input.required<string>();
  protected readonly changed = signal(false);
  protected readonly failure = signal('');

  protected readonly entry = form(
    signal({ password: '' }),
    (path) => {
      required(path.password);
      minLength(path.password, 10);
    },
    {
      submission: {
        action: async (field) => {
          this.failure.set('');
          try {
            await this.session.resetPassword(this.token(), field().value().password);
            this.session.refresh();
            this.changed.set(true);
          } catch (error) {
            this.failure.set(explain(error, this.i18n));
          }
        },
      },
    },
  );

  constructor() {
    pageTitle(() => this.t('Nouveau mot de passe', 'New password'));
  }
}
