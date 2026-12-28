import {
  booleanAttribute,
  ChangeDetectionStrategy,
  Component,
  computed,
  ElementRef,
  inject,
  input,
  model,
  signal,
  viewChild,
} from '@angular/core';
import type { CarZone, DamageKind, MarkDto, MarkInput } from '../core/api.types';
import { I18n } from '../core/i18n';
import { keysOf, Labels } from '../core/labels';

const WIDTH = 420;
const HEIGHT = 190;
const CENTERS: Record<CarZone, [number, number]> = {
  FrontLeft: [352, 44],
  FrontRight: [352, 146],
  Hood: [338, 95],
  DoorsLeft: [205, 34],
  DoorsRight: [205, 156],
  Roof: [195, 95],
  RearLeft: [62, 44],
  RearRight: [62, 146],
  Trunk: [58, 95],
};

/** Which part of the car a point of the drawing belongs to. The front is on the right. */
export function zoneAt(x: number, y: number): CarZone {
  const column = x > 300 ? 0 : x < 115 ? 2 : 1;
  const row = y < 62 ? 0 : y > 128 ? 1 : 2;
  const zones: CarZone[][] = [
    ['FrontLeft', 'FrontRight', 'Hood'],
    ['DoorsLeft', 'DoorsRight', 'Roof'],
    ['RearLeft', 'RearRight', 'Trunk'],
  ];
  return zones[column][row];
}

/** The car seen from above. Known marks are grey, the new ones are numbered and can be placed with a click or a list. */
@Component({
  selector: 'fl-car-plan',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (!readonly()) {
      <div class="fl-row" role="group" [attr.aria-label]="t('Type de dégât', 'Kind of damage')">
        @for (kind of kinds; track kind) {
          <button
            type="button"
            class="fl-chip"
            [attr.aria-pressed]="kind === chosen()"
            (click)="chosen.set(kind)"
          >
            {{ labels.damage(kind) }}
          </button>
        }
      </div>
    }
    <svg
      #plan
      [attr.viewBox]="'0 0 ${WIDTH} ${HEIGHT}'"
      role="img"
      [class.active]="!readonly()"
      [attr.aria-label]="t('Voiture vue de dessus', 'Car seen from above')"
      (click)="place($event)"
    >
      <path
        [attr.fill]="paint()"
        stroke="#0b3b46"
        stroke-opacity=".5"
        stroke-width="2"
        d="M44 38C70 22 112 20 150 21H300C352 21 392 34 402 70C406 85 406 105 402 120C392 156 352 169 300 169H150C112 170 70 168 44 152C30 132 30 58 44 38Z"
      />
      <path
        fill="#23414b"
        d="M262 40Q306 95 262 150L290 156Q330 95 290 34ZM118 46Q98 95 118 144L96 148Q70 95 96 42ZM128 34H252L246 44H134ZM128 156H252L246 146H134Z"
      />
      <rect x="126" y="50" width="126" height="90" rx="16" fill="#fff" opacity=".2" />
      <path
        fill="none"
        stroke="#0b3b46"
        stroke-opacity=".3"
        stroke-width="2"
        d="M322 46Q352 95 322 144"
      />
      <path fill="#fff5d6" d="M384 50l12 16-4 6-14-15ZM384 140l12-16-4-6-14 15Z" />
      <path fill="#c92a23" d="M40 48l-6 20 6 2 7-18ZM40 142l-6-20 6-2 7 18Z" />
      <path fill="#53656c" d="M276 22l6-14 14 3-6 12ZM276 168l6 14 14-3-6-12Z" />
      @for (mark of known(); track mark.id) {
        <circle
          [attr.cx]="mark.x * ${WIDTH}"
          [attr.cy]="mark.y * ${HEIGHT}"
          r="8"
          fill="#53656c"
          stroke="#fff"
          stroke-width="2.5"
        />
      }
      @for (mark of marks(); track $index) {
        <g>
          <circle
            [attr.cx]="mark.x * ${WIDTH}"
            [attr.cy]="mark.y * ${HEIGHT}"
            r="13"
            fill="#0b3b46"
            stroke="#fff"
            stroke-width="3"
          />
          <text [attr.x]="mark.x * ${WIDTH}" [attr.y]="mark.y * ${HEIGHT} + 5">
            {{ $index + 1 }}
          </text>
        </g>
      }
    </svg>
    @if (!readonly()) {
      <div class="fl-row">
        <select
          class="fl-input zone"
          #zone
          [attr.aria-label]="t('Zone de la voiture', 'Part of the car')"
        >
          @for (key of zones; track key) {
            <option [value]="key">{{ labels.zone(key) }}</option>
          }
        </select>
        <button type="button" class="fl-link" (click)="add(center(zone.value))">
          {{ t('Ajouter dans cette zone', 'Add to this part') }}
        </button>
      </div>
    }
    <ul>
      @if (known().length) {
        <li class="known">
          {{ t('Déjà notés', 'Already noted') }}{{ t(' :', ':') }} {{ knownWords() }}.
        </li>
      }
      @for (mark of marks(); track $index) {
        <li>
          <span
            >{{ $index + 1 }}. {{ labels.damage(mark.kind) }},
            {{ labels.zone(mark.zone).toLowerCase() }}</span
          >
          @if (upload()) {
            <label class="fl-link photo">
              {{
                mark.photoFileId
                  ? t('Photo jointe', 'Photo attached')
                  : t('Joindre une photo', 'Attach a photo')
              }}
              <input
                class="fl-visually-hidden"
                type="file"
                accept="image/jpeg,image/png"
                #file
                (change)="attach($index, file)"
              />
            </label>
          }
          <button type="button" class="fl-link" (click)="remove($index)">
            {{ t('Retirer', 'Remove') }}<span class="fl-visually-hidden"> {{ $index + 1 }}</span>
          </button>
        </li>
      } @empty {
        @if (!known().length) {
          <li class="known">{{ t('Aucun dégât noté.', 'No damage noted.') }}</li>
        }
      }
    </ul>
  `,
  styles: `
    :host {
      display: grid;
      gap: 10px;
    }
    svg {
      display: block;
      width: 100%;
      padding: 8px;
      border-radius: 14px;
      background: var(--fl-limewash);
      box-shadow: inset 0 0 0 1.5px var(--fl-line);
    }
    svg.active {
      cursor: crosshair;
    }
    text {
      font: 700 14px var(--fl-text);
      fill: #fff;
      text-anchor: middle;
    }
    .zone {
      width: auto;
    }
    ul {
      margin: 0;
      padding: 0;
      list-style: none;
    }
    li {
      display: flex;
      justify-content: space-between;
      gap: 12px;
      padding: 3px 0;
    }
    .photo {
      margin-left: auto;
      cursor: pointer;
    }
    .photo:focus-within {
      outline: 3px solid var(--fl-focus);
      outline-offset: 2px;
    }
    .known {
      color: var(--fl-grey);
      font-size: 15px;
    }
  `,
})
export class CarPlan {
  protected readonly t = inject(I18n).t;
  protected readonly labels = inject(Labels);
  protected readonly kinds = keysOf.damages;
  protected readonly zones = keysOf.zones;

  readonly paint = input.required<string>();
  readonly known = input<MarkDto[]>([]);
  readonly marks = model<MarkInput[]>([]);
  /** Sends a photo to the server and gives its id. Without it, the marks have no photo. */
  readonly upload = input<(photo: File) => Promise<string | undefined>>();
  readonly readonly = input(false, { transform: booleanAttribute });

  protected readonly chosen = signal<DamageKind>('Scratch');
  protected readonly knownWords = computed(() =>
    this.known()
      .map(
        (mark) =>
          `${this.labels.damage(mark.kind).toLowerCase()} (${this.labels.zone(mark.zone).toLowerCase()})`,
      )
      .join(', '),
  );
  private readonly plan = viewChild.required<ElementRef<SVGSVGElement>>('plan');

  protected center = (zone: string) => CENTERS[zone as CarZone];

  protected place(event: MouseEvent): void {
    if (this.readonly()) return;
    const matrix = this.plan().nativeElement.getScreenCTM()!.inverse();
    const { x, y } = new DOMPoint(event.clientX, event.clientY).matrixTransform(matrix);
    if (x > 34 && x < 404 && y > 20 && y < 170) this.add([x, y]);
  }

  protected add([x, y]: [number, number]): void {
    const mark = {
      kind: this.chosen(),
      zone: zoneAt(x, y),
      x: x / WIDTH,
      y: y / HEIGHT,
      photoFileId: null,
    };
    this.marks.update((marks) => [...marks, mark]);
  }

  protected async attach(index: number, field: HTMLInputElement): Promise<void> {
    const photo = field.files?.[0];
    field.value = '';
    const photoFileId = photo && (await this.upload()!(photo));
    if (photoFileId)
      this.marks.update((marks) =>
        marks.map((mark, i) => (i === index ? { ...mark, photoFileId } : mark)),
      );
  }

  protected remove(index: number): void {
    this.marks.update((marks) => marks.filter((_, i) => i !== index));
  }
}
