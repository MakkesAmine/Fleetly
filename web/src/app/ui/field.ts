import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { I18n } from '../core/i18n';

/** The part of a form field that is read here, whatever the type of its value. */
type Watched = () => {
  touched(): boolean;
  invalid(): boolean;
  errors(): readonly { kind: string; message?: string }[];
};

/** A label, its input and what is wrong with it, said once the person has left the field. */
@Component({
  selector: 'fl-field',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <label>
      <span class="name"
        >{{ label() }}
        @if (optional()) {
          <small> {{ t('(facultatif)', '(optional)') }}</small>
        }
      </span>
      <ng-content />
      @if (hint()) {
        <small class="hint">{{ hint() }}</small>
      }
    </label>
    <p class="error" role="status">{{ error() }}</p>
  `,
  styles: `
    :host {
      display: block;
      min-width: 0;
    }
    label {
      display: block;
    }
    .name {
      display: block;
      margin-bottom: 5px;
      font-size: 15px;
      font-weight: 600;
    }
    small {
      color: var(--fl-grey);
      font-weight: 400;
    }
    .hint {
      display: block;
      margin-top: 4px;
      font-size: 13.5px;
      line-height: 1.35;
    }
    .error {
      min-height: 20px;
      margin-top: 3px;
      color: var(--fl-stop);
      font-size: 14px;
      font-weight: 550;
      line-height: 1.35;
    }
  `,
})
export class Field {
  protected readonly t = inject(I18n).t;
  readonly label = input.required<string>();
  readonly hint = input('');
  readonly optional = input(false);
  readonly of = input<Watched>();

  protected readonly error = computed(() => {
    const state = this.of()?.();
    if (!state?.touched() || !state.invalid()) return '';
    const error = state.errors()[0];
    if (!error) return '';
    const limit = error as { min?: number | Date; max?: number | Date; minLength?: number };
    switch (error.kind) {
      case 'required':
        return this.t('À remplir.', 'Fill this in.');
      case 'email':
        return this.t('Une adresse comme nom@example.com.', 'An address such as name@example.com.');
      case 'minLength':
        return this.t(
          `Au moins ${limit.minLength} caractères.`,
          `At least ${limit.minLength} characters.`,
        );
      case 'min':
        return this.t(`Au moins ${limit.min}.`, `At least ${limit.min}.`);
      case 'max':
        return this.t(`Au plus ${limit.max}.`, `At most ${limit.max}.`);
      default:
        return error.message ?? this.t('Valeur incorrecte.', 'Wrong value.');
    }
  });
}
