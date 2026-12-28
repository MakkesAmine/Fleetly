import { httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { MatButton } from '@angular/material/button';
import type { InvitationDto } from '../core/api.types';
import { explain } from '../core/errors';
import { I18n } from '../core/i18n';
import { Labels } from '../core/labels';
import { pageTitle } from '../core/page-title';
import { Session } from '../core/session';
import { CodeForm } from './code-form';
import { Door } from './door';
import { goNext } from './next';
import { RegisterForm } from './register-form';
import { SignInForm } from './sign-in-form';

/** The link given to a new colleague. It works once, for one address. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CodeForm, Door, MatButton, RegisterForm, SignInForm],
  template: `
    <fl-door>
      @if (invitation.hasValue()) {
        @let invited = invitation.value();
        <h1>{{ t('Rejoindre', 'Join') }} {{ invited.agencyName }}</h1>
        <p>
          {{ t('Invitation pour', 'Invitation for') }} <strong>{{ invited.email }}</strong>,
          {{ t('comme', 'as') }} {{ labels.role(invited.role).toLowerCase() }}.
        </p>
        @if (session.account(); as account) {
          @if (sameAddress() && !account.emailConfirmed) {
            <fl-code-form (done)="accept()" />
          } @else if (sameAddress()) {
            <button matButton="filled" (click)="accept()">
              {{ t("Accepter l'invitation", 'Accept the invitation') }}
            </button>
          } @else {
            <p class="fl-notice">
              {{ t('Vous êtes connecté avec', 'You are signed in as') }} {{ account.email }}.
              {{
                t(
                  "Déconnectez-vous pour utiliser l'adresse invitée.",
                  'Sign out to use the invited address.'
                )
              }}
            </p>
            <button matButton="outlined" (click)="session.signOut()">
              {{ t('Se déconnecter', 'Sign out') }}
            </button>
          }
        } @else if (known()) {
          <fl-sign-in-form (done)="arrive()" />
          <button class="fl-link" (click)="known.set(false)">
            {{ t('Créer un compte', 'Create an account') }}
          </button>
        } @else {
          <fl-register-form [address]="invited.email" />
          <button class="fl-link" (click)="known.set(true)">
            {{ t("J'ai déjà un compte", 'I already have an account') }}
          </button>
        }
        @if (failure()) {
          <p class="fl-error" role="alert">{{ failure() }}</p>
        }
      } @else if (invitation.error()) {
        <h1>{{ t("Ce lien n'est plus valable", 'This link is no longer valid') }}</h1>
        <p>
          {{
            t(
              "Il a servi, il a expiré ou il a été retiré. Demandez-en un autre à l'agence.",
              'It was used, it expired or it was withdrawn. Ask the agency for another one.'
            )
          }}
        </p>
      }
    </fl-door>
  `,
  styles: `
    h1 {
      font-size: clamp(30px, 3.2vw, 44px);
    }
    button {
      justify-self: start;
    }
  `,
})
export default class Invitation {
  private readonly i18n = inject(I18n);
  private readonly go = goNext();
  protected readonly t = this.i18n.t;
  protected readonly labels = inject(Labels);
  protected readonly session = inject(Session);
  readonly token = input.required<string>();

  protected readonly invitation = httpResource<InvitationDto>(
    () => `/api/invitations/${encodeURIComponent(this.token())}`,
  );
  protected readonly known = signal(false);
  protected readonly failure = signal('');
  protected readonly sameAddress = computed(
    () =>
      this.invitation.hasValue() &&
      this.session.account()?.email.toLowerCase() === this.invitation.value().email.toLowerCase(),
  );

  constructor() {
    pageTitle(() => this.t('Invitation', 'Invitation'));
  }

  protected arrive(): void {
    if (this.sameAddress() && this.session.account()?.emailConfirmed) void this.accept();
  }

  protected async accept(): Promise<void> {
    try {
      await this.session.accept(this.token());
      await this.go(`/office/${this.invitation.value()!.agencySlug}/today`);
    } catch (error) {
      this.failure.set(explain(error, this.i18n));
    }
  }
}
