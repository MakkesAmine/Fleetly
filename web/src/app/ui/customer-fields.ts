import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import {
  email,
  FieldTree,
  FormField,
  minLength,
  required,
  SchemaPathTree,
} from '@angular/forms/signals';
import type { CustomerInput } from '../core/api.types';
import { I18n } from '../core/i18n';
import { Field } from './field';

export const noCustomer = (): CustomerInput => ({
  fullName: '',
  email: '',
  phone: '',
  address: '',
  city: '',
  birthDate: '',
  licenseNumber: '',
  licenseIssuedOn: '',
  acceptsWhatsapp: false,
});

/** The rules of a customer, the same on the storefront and at the desk. The server checks them again. */
export function customerRules(path: SchemaPathTree<CustomerInput>): void {
  for (const field of [
    path.fullName,
    path.email,
    path.phone,
    path.address,
    path.city,
    path.birthDate,
    path.licenseNumber,
    path.licenseIssuedOn,
  ])
    required(field);
  email(path.email);
  minLength(path.phone, 4);
  minLength(path.address, 3);
}

@Component({
  selector: 'fl-customer-fields',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Field, FormField],
  host: { class: 'fl-form' },
  template: `
    @let f = of();
    <fl-field
      class="wide"
      [label]="t('Prénom et nom, comme sur le permis', 'Full name, as on the licence')"
      [of]="f.fullName"
    >
      <input class="fl-input" type="text" autocomplete="name" [formField]="f.fullName" />
    </fl-field>
    @if (askEmail()) {
      <fl-field [label]="t('Adresse e-mail', 'Email address')" [of]="f.email">
        <input class="fl-input" type="email" autocomplete="email" [formField]="f.email" />
      </fl-field>
    }
    <fl-field [label]="t('Téléphone', 'Phone')" [of]="f.phone">
      <input class="fl-input" type="tel" autocomplete="tel" [formField]="f.phone" />
    </fl-field>
    <fl-field [label]="t('Adresse', 'Address')" [of]="f.address">
      <input class="fl-input" type="text" autocomplete="street-address" [formField]="f.address" />
    </fl-field>
    <fl-field [label]="t('Ville', 'City')" [of]="f.city">
      <input class="fl-input" type="text" autocomplete="address-level2" [formField]="f.city" />
    </fl-field>
    <fl-field [label]="t('Date de naissance', 'Date of birth')" [of]="f.birthDate">
      <input class="fl-input" type="date" autocomplete="bday" [formField]="f.birthDate" />
    </fl-field>
    <fl-field [label]="t('Numéro du permis', 'Licence number')" [of]="f.licenseNumber">
      <input class="fl-input" type="text" autocomplete="off" [formField]="f.licenseNumber" />
    </fl-field>
    <fl-field [label]="t('Permis délivré le', 'Licence issued on')" [of]="f.licenseIssuedOn">
      <input class="fl-input" type="date" [formField]="f.licenseIssuedOn" />
    </fl-field>
    <label class="fl-check wide">
      <input type="checkbox" [formField]="f.acceptsWhatsapp" />
      <span>
        @if (askEmail()) {
          {{ t('Le client accepte que', 'The customer agrees that') }} {{ agency() }}
          {{
            t(
              'lui écrive aussi sur WhatsApp au sujet de ses locations.',
              'also writes to them on WhatsApp about their rentals.'
            )
          }}
        } @else {
          {{ agency() }}
          {{
            t(
              'peut aussi m’écrire sur WhatsApp au sujet de mes locations.',
              'may also write to me on WhatsApp about my rentals.'
            )
          }}
        }
      </span>
    </label>
  `,
})
export class CustomerFields {
  protected readonly t = inject(I18n).t;
  readonly of = input.required<FieldTree<CustomerInput>>();
  /** Named in the permission to write on WhatsApp, as its rules require. */
  readonly agency = input.required<string>();
  /** At the desk, the employee fills this in. Online, messages go to the address of the account, already proven. */
  readonly askEmail = input(true);
}
