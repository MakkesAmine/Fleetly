import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  linkedSignal,
  signal,
} from '@angular/core';
import {
  email,
  form,
  FormField,
  FormRoot,
  maxLength,
  minLength,
  pattern,
  required,
} from '@angular/forms/signals';
import { MatButton } from '@angular/material/button';
import { Router } from '@angular/router';
import { explain } from '../core/errors';
import { I18n } from '../core/i18n';
import { pageTitle } from '../core/page-title';
import { Session } from '../core/session';
import { Field } from '../ui/field';
import { CodeForm } from './code-form';
import { Door } from './door';
import { RegisterForm } from './register-form';
import { SignInForm } from './sign-in-form';

/** "Étoile du Sud" gives etoile-du-sud. */
export const slugOf = (name: string) =>
  name
    .normalize('NFD')
    .replace(/\p{M}/gu, '')
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, '-')
    .slice(0, 40)
    .replace(/^-+|-+$/g, '');

/** An agency opens by itself: an account, a proven address, then what the contracts and invoices need. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CodeForm, Door, Field, FormField, FormRoot, MatButton, RegisterForm, SignInForm],
  template: `
    <fl-door>
      <h1>{{ t('Ouvrir mon agence', 'Open my agency') }}</h1>
      <ol>
        @for (name of steps(); track $index) {
          <li
            [class.done]="$index < step()"
            [attr.aria-current]="$index === step() ? 'step' : null"
          >
            {{ name }}
          </li>
        }
      </ol>
      @switch (step()) {
        @case (0) {
          <p>
            {{
              t(
                'Commencez par votre compte. Vous serez l’administrateur de l’agence, et vous inviterez ensuite votre équipe.',
                'Start with your account. You will be the administrator of the agency, then invite your team.'
              )
            }}
          </p>
          @if (known()) {
            <fl-sign-in-form />
          } @else {
            <fl-register-form />
          }
          <button type="button" class="fl-link" (click)="known.set(!known())">
            {{
              known()
                ? t('Créer un compte', 'Create an account')
                : t("J'ai déjà un compte", 'I already have an account')
            }}
          </button>
        }
        @case (1) {
          <fl-code-form />
        }
        @default {
          <p>
            {{
              t(
                'Ces informations s’impriment sur vos contrats et vos factures. Vous pourrez les corriger dans les réglages.',
                'These details are printed on your contracts and invoices. You can correct them in the settings.'
              )
            }}
          </p>
          <form [formRoot]="entry">
            <fl-field
              [label]="t('Nom de l’agence', 'Name of the agency')"
              [of]="entry.name"
              [hint]="t('Celui que vos clients verront.', 'The one your customers will see.')"
            >
              <input
                #name
                class="fl-input"
                type="text"
                [formField]="entry.name"
                (input)="follow(name.value)"
              />
            </fl-field>
            <fl-field
              [label]="t('Adresse de votre vitrine', 'Address of your storefront')"
              [of]="entry.slug"
              [hint]="site + entry.slug().value()"
            >
              <input
                class="fl-input"
                type="text"
                autocapitalize="none"
                spellcheck="false"
                [formField]="entry.slug"
              />
            </fl-field>
            <fl-field [label]="t('Raison sociale', 'Legal name')" [of]="entry.legalName">
              <input class="fl-input" type="text" [formField]="entry.legalName" />
            </fl-field>
            <fl-field [label]="t('Matricule fiscal', 'Tax number')" [of]="entry.taxId">
              <input class="fl-input" type="text" [formField]="entry.taxId" />
            </fl-field>
            <fl-field [label]="t('Adresse', 'Address')" [of]="entry.address">
              <input
                class="fl-input"
                type="text"
                autocomplete="street-address"
                [formField]="entry.address"
              />
            </fl-field>
            <fl-field [label]="t('Ville', 'City')" [of]="entry.city">
              <input
                class="fl-input"
                type="text"
                autocomplete="address-level2"
                [formField]="entry.city"
              />
            </fl-field>
            <fl-field
              [label]="t('Téléphone de l’agence', 'Phone of the agency')"
              [of]="entry.phone"
            >
              <input class="fl-input" type="tel" autocomplete="tel" [formField]="entry.phone" />
            </fl-field>
            <fl-field
              [label]="t('E-mail de l’agence', 'Email of the agency')"
              [of]="entry.email"
              [hint]="
                t(
                  'Les nouvelles réservations y sont annoncées.',
                  'New reservations are announced there.'
                )
              "
            >
              <input class="fl-input" type="email" [formField]="entry.email" />
            </fl-field>
            @if (failure()) {
              <p class="fl-error" role="alert">{{ failure() }}</p>
            }
            <button matButton="filled" type="submit" [disabled]="entry().submitting()">
              {{ t('Ouvrir l’agence', 'Open the agency') }}
            </button>
          </form>
        }
      }
    </fl-door>
  `,
  styles: `
    h1 {
      font-size: clamp(30px, 3.2vw, 44px);
    }
    /* Three milestones along the road */
    ol {
      display: grid;
      grid-template-columns: repeat(3, 1fr);
      margin: 0;
      padding: 0;
      counter-reset: step;
      list-style: none;
    }
    li {
      position: relative;
      display: grid;
      gap: 6px;
      justify-items: start;
      color: var(--fl-grey);
      font-size: 14.5px;
      font-weight: 600;
      counter-increment: step;
    }
    li::before {
      content: counter(step);
      z-index: 1;
      display: grid;
      place-items: center;
      width: 32px;
      height: 32px;
      border-radius: 50%;
      background: var(--fl-white);
      box-shadow: inset 0 0 0 2px var(--fl-petrol);
      color: var(--fl-petrol);
      font: 750 16px/1 var(--fl-display);
    }
    li:not(:last-child)::after {
      content: '';
      position: absolute;
      top: 15px;
      right: 6px;
      left: 38px;
      height: 3px;
      background: repeating-linear-gradient(90deg, var(--fl-line) 0 10px, transparent 10px 17px);
    }
    li[aria-current] {
      color: inherit;
    }
    li.done::before,
    li[aria-current]::before {
      background: var(--fl-petrol);
      color: var(--fl-white);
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
export default class NewAgency {
  private readonly i18n = inject(I18n);
  private readonly router = inject(Router);
  private readonly session = inject(Session);
  protected readonly t = this.i18n.t;
  protected readonly site = `${location.host}/a/`;
  protected readonly known = signal(false);
  protected readonly failure = signal('');

  protected readonly steps = computed(() => [
    this.t('Compte', 'Account'),
    this.t('Adresse e-mail', 'Email address'),
    this.t('Agence', 'Agency'),
  ]);
  protected readonly step = computed(() => {
    const account = this.session.account();
    return !account ? 0 : account.emailConfirmed ? 2 : 1;
  });

  private readonly model = linkedSignal(() => ({
    name: '',
    slug: '',
    legalName: '',
    address: '',
    city: '',
    taxId: '',
    phone: '',
    email: this.session.account()?.email ?? '',
  }));
  protected readonly entry = form(
    this.model,
    (path) => {
      for (const field of [
        path.name,
        path.slug,
        path.legalName,
        path.address,
        path.city,
        path.taxId,
        path.phone,
        path.email,
      ])
        required(field);
      maxLength(path.name, 60);
      maxLength(path.slug, 40);
      maxLength(path.legalName, 120);
      maxLength(path.taxId, 40);
      maxLength(path.address, 200);
      maxLength(path.city, 80);
      maxLength(path.phone, 40);
      minLength(path.name, 2);
      minLength(path.legalName, 2);
      pattern(path.slug, /^[a-z0-9][a-z0-9-]{1,38}[a-z0-9]$/, {
        message: () =>
          this.t(
            'De 3 à 40 lettres sans accent, chiffres ou tirets.',
            'From 3 to 40 plain letters, digits or hyphens.',
          ),
      });
      minLength(path.taxId, 3);
      minLength(path.address, 3);
      minLength(path.phone, 4);
      email(path.email);
    },
    {
      submission: {
        action: async (field) => {
          this.failure.set('');
          const request = field().value();
          try {
            await this.session.openAgency(request);
            await this.router.navigate(['/office', request.slug, 'today']);
          } catch (error) {
            this.failure.set(explain(error, this.i18n));
          }
        },
      },
    },
  );

  private proposed = '';

  constructor() {
    pageTitle(() => this.t('Ouvrir mon agence', 'Open my agency'));
  }

  /** The address follows the name until the person writes their own. */
  protected follow(name: string): void {
    const address = this.entry.slug().value;
    if (address() !== this.proposed) return;
    this.proposed = slugOf(name);
    address.set(this.proposed);
  }
}
