import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  model,
  output,
  signal,
} from '@angular/core';
import { CAR_MODELS, CarModel } from '../core/car-models';
import { I18n } from '../core/i18n';

/** The photos kept on this site, by model. Any other car is shown by its drawing. */
@Component({
  selector: 'fl-model-picker',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <input
      #find
      class="fl-input"
      type="search"
      [placeholder]="t('Chercher : Clio, Duster, MG…', 'Search: Clio, Duster, MG…')"
      [attr.aria-label]="t('Chercher un modèle', 'Search a model')"
      (input)="words.set(find.value)"
    />
    <div
      class="choices"
      role="radiogroup"
      [attr.aria-label]="t('Photo du modèle', 'Photo of the model')"
    >
      @for (car of found(); track car.key) {
        <button
          type="button"
          role="radio"
          [attr.aria-checked]="car.key === photo()"
          (click)="choose(car)"
        >
          <img
            [src]="'/cars/' + car.key + '-t.webp'"
            alt=""
            loading="lazy"
            width="320"
            height="180"
          />
          {{ car.name }}
        </button>
      }
      <button type="button" role="radio" [attr.aria-checked]="!photo()" (click)="photo.set(null)">
        <span class="none">{{ t('Dessin', 'Drawing') }}</span>
        {{ t('Autre modèle', 'Another model') }}
      </button>
    </div>
  `,
  styles: `
    :host {
      display: grid;
      gap: 10px;
    }
    .choices {
      display: grid;
      grid-template-columns: repeat(auto-fill, minmax(118px, 1fr));
      gap: 10px 8px;
      max-height: 238px;
      padding: 4px;
      overflow-y: auto;
    }
    button {
      display: grid;
      gap: 5px;
      align-content: start;
      padding: 5px 5px 7px;
      border: 0;
      border-radius: 13px;
      background: none;
      color: inherit;
      font: 600 13.5px/1.2 var(--fl-text);
      cursor: pointer;
      transition: background 0.2s;
    }
    button:hover {
      background: var(--fl-azure-light);
    }
    button[aria-checked='true'] {
      background: var(--fl-petrol);
      color: var(--fl-white);
    }
    img,
    .none {
      display: grid;
      place-items: center;
      width: 100%;
      height: auto;
      aspect-ratio: 16 / 9;
      border-radius: 9px;
      object-fit: cover;
    }
    .none {
      background: #dcebf0;
      color: var(--fl-petrol);
    }
  `,
})
export class ModelPicker {
  protected readonly t = inject(I18n).t;
  readonly photo = model.required<string | null>();
  readonly picked = output<CarModel>();
  protected readonly words = signal('');
  protected readonly found = computed(() => {
    const words = this.words().trim().toLowerCase();
    return CAR_MODELS.filter((car) => car.name.toLowerCase().includes(words));
  });

  protected choose(car: CarModel): void {
    this.photo.set(car.key);
    this.picked.emit(car);
  }
}
