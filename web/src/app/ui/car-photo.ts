import {
  booleanAttribute,
  ChangeDetectionStrategy,
  Component,
  computed,
  input,
  linkedSignal,
} from '@angular/core';
import type { VehicleBody } from '../core/api.types';
import { Car } from './car';

/** A photo of the model, not of this very car: the storefront says so. Without a photo, the drawing in the real colour. */
@Component({
  selector: 'fl-car-photo',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Car],
  host: { '[class.drawn]': '!shown()' },
  template: `
    @if (shown(); as key) {
      <img
        [src]="'/cars/' + key + (big() ? '.webp' : '-s.webp')"
        [srcset]="set()"
        [sizes]="sizes()"
        [alt]="alt()"
        [loading]="eager() ? 'eager' : 'lazy'"
        [attr.fetchpriority]="eager() ? 'high' : null"
        decoding="async"
        width="640"
        height="360"
        (error)="shown.set(null)"
      />
    } @else {
      <fl-car [body]="body()" [paint]="paint()" />
    }
  `,
  styles: `
    :host {
      display: block;
      overflow: hidden;
      aspect-ratio: 16 / 9;
      border-radius: 14px;
      background: linear-gradient(180deg, #dcebf0, #f2f8f9 62%, #cfdde2 62%);
    }
    img {
      display: block;
      width: 100%;
      height: 100%;
      object-fit: cover;
    }
    :host(.drawn) {
      display: grid;
      place-items: center;
      padding: 6% 9% 0;
    }
    fl-car {
      width: 100%;
    }
  `,
})
export class CarPhoto {
  readonly photo = input.required<string | null>();
  readonly body = input.required<VehicleBody>();
  readonly paint = input.required<string>();
  /** Only when the name is not written next to the photo. */
  readonly alt = input('');
  /** Width on the screen, for the browser to choose the lightest file. */
  readonly sizes = input('240px');
  readonly eager = input(false, { transform: booleanAttribute });
  readonly big = input(false, { transform: booleanAttribute });

  /** A photo that does not arrive gives its place to the drawing. */
  protected readonly shown = linkedSignal(() => this.photo());
  protected readonly set = computed(() => {
    const file = `/cars/${this.shown()}`;
    return `${file}-t.webp 320w, ${file}-s.webp 640w, ${file}.webp 1280w`;
  });
}
