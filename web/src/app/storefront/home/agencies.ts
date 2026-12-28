import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import type { AgencyCard } from '../../core/api.types';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { nameOf } from '../../core/car-models';

/** Three rows of three: the others wait for a click. */
const FIRST = 9;

/** Each agency through its cars. A small photo, touched, takes the place of the large one. */
@Component({
  selector: 'fl-agencies',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, MatButton],
  template: `
    <h2>
      {{ t('Des agences, et leurs vraies voitures', 'Agencies, and the cars they really have') }}
    </h2>
    <div class="row">
      @for (agency of visible(); track agency.slug) {
        @let shown = chosen()[agency.slug] ?? agency.photoKeys[0];
        <article>
          <div class="stage">
            @for (key of agency.photoKeys; track key) {
              @if (key === shown) {
                <img
                  [src]="'/cars/' + key + '-s.webp'"
                  [srcset]="'/cars/' + key + '-s.webp 640w, /cars/' + key + '.webp 1280w'"
                  sizes="(max-width: 820px) 92vw, 30vw"
                  [alt]="name(key)"
                  loading="lazy"
                  width="640"
                  height="360"
                />
              }
            }
            <p class="fl-glass">{{ name(shown) }}</p>
          </div>
          <div
            class="film"
            role="group"
            [attr.aria-label]="t('Voitures de', 'Cars of') + ' ' + agency.name"
          >
            @for (key of agency.photoKeys; track key) {
              <button
                type="button"
                [attr.aria-label]="name(key)"
                [attr.aria-pressed]="key === shown"
                (pointerenter)="show(agency.slug, key)"
                (click)="show(agency.slug, key)"
              >
                <img
                  [src]="'/cars/' + key + '-t.webp'"
                  alt=""
                  loading="lazy"
                  width="320"
                  height="180"
                />
              </button>
            }
          </div>
          <h3>{{ agency.name }}, {{ agency.city }}</h3>
          <p>
            {{ i18n.count(agency.cars, ['voiture', 'voitures'], ['car', 'cars']) }}
            @if (agency.fromMillimes) {
              {{ t('dès', 'from') }} <b>{{ format.dinars(agency.fromMillimes) }}</b>
              {{ t('par jour, taxes comprises', 'a day, taxes included') }}
            }
          </p>
          <a class="fl-link" [routerLink]="['/a', agency.slug]"
            >{{ t('Voir les voitures de', 'See the cars of') }} {{ agency.name }}</a
          >
        </article>
      }
    </div>
    @if (visible().length < agencies().length) {
      <button matButton="outlined" class="more" (click)="all.set(true)">
        {{ t('Voir les autres agences', 'See the other agencies') }}
        ({{ agencies().length - visible().length }})
      </button>
    }
  `,
  styles: `
    :host {
      display: block;
      padding: clamp(48px, 6.5vw, 96px) var(--side) clamp(40px, 5vw, 72px);
    }
    h2 {
      max-width: 20ch;
      margin-bottom: 30px;
      font-size: clamp(29px, 3.4vw, 50px);
    }
    .row {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(min(100%, 310px), 1fr));
      gap: 40px clamp(20px, 2.6vw, 40px);
    }
    .stage {
      position: relative;
      overflow: hidden;
      aspect-ratio: 16 / 9.5;
      border-radius: 110px 110px 16px 16px;
      background: #dce8ec;
    }
    .stage img {
      width: 100%;
      height: 100%;
      object-fit: cover;
      animation: arrive 0.5s var(--fl-soft) both;
    }
    .stage p {
      position: absolute;
      bottom: 12px;
      left: 12px;
      padding: 5px 14px;
      border-radius: 999px;
      font-weight: 650;
    }
    @keyframes arrive {
      from {
        opacity: 0;
        scale: 1.05;
      }
    }
    .film {
      display: grid;
      grid-template-columns: repeat(8, 1fr);
      gap: 6px;
      margin: 8px 0 16px;
    }
    .film button {
      overflow: hidden;
      min-width: 0;
      padding: 0;
      border: 0;
      border-radius: 8px;
      background: none;
      cursor: pointer;
      line-height: 0;
      opacity: 0.72;
      transition: opacity 0.2s;
    }
    .film button img {
      width: 100%;
      height: auto;
      aspect-ratio: 4 / 3;
      object-fit: cover;
    }
    .film button:hover,
    .film button[aria-pressed='true'] {
      opacity: 1;
    }
    .film button[aria-pressed='true'] {
      box-shadow: 0 0 0 2.5px var(--fl-petrol);
    }
    .more {
      margin-top: 32px;
    }
    h3 {
      font-size: 25px;
    }
    article > p {
      margin: 5px 0 6px;
      color: var(--fl-grey);
    }
    b {
      color: var(--fl-petrol);
    }
  `,
})
export class Agencies {
  protected readonly i18n = inject(I18n);
  protected readonly t = this.i18n.t;
  protected readonly format = inject(Format);
  protected readonly name = nameOf;
  readonly agencies = input.required<AgencyCard[]>();
  protected readonly all = signal(false);
  protected readonly visible = computed(() =>
    this.all() ? this.agencies() : this.agencies().slice(0, FIRST),
  );
  protected readonly chosen = signal<Record<string, string>>({});
  protected show = (slug: string, key: string) =>
    this.chosen.update((chosen) => ({ ...chosen, [slug]: key }));
}
