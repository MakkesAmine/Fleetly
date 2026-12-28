import { httpResource } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  Injector,
  signal,
} from '@angular/core';
import { MatButton } from '@angular/material/button';
import { Router, RouterLink } from '@angular/router';
import { kept } from '../../core/api';
import type { FleetVehicle, VehicleState } from '../../core/api.types';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { Labels } from '../../core/labels';
import { pageTitle } from '../../core/page-title';
import { CarPhoto } from '../../ui/car-photo';
import { Drawer } from '../../ui/drawer';
import { Icon } from '../../ui/icon';
import { Plate } from '../../ui/plate';
import { Office } from '../office';
import { NewVehiclePanel } from './new-vehicle-panel';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CarPhoto, Icon, MatButton, Plate, RouterLink],
  template: `
    <div class="fl-page-head">
      <div>
        <h1>{{ t('Parc', 'Fleet') }}</h1>
        <p>{{ i18n.count(shown().length, ['voiture', 'voitures'], ['car', 'cars']) }}</p>
      </div>
      @if (office.admin()) {
        <button matButton="filled" (click)="add()">
          {{ t('Ajouter une voiture', 'Add a car') }}
        </button>
      }
    </div>
    <div class="fl-row filters">
      <input
        class="fl-input"
        type="search"
        #find
        (input)="search.set(find.value)"
        [placeholder]="t('Nom ou plaque', 'Name or plate')"
        [attr.aria-label]="t('Chercher une voiture', 'Search a car')"
      />
      <button
        type="button"
        class="fl-chip"
        [attr.aria-pressed]="!state()"
        (click)="state.set(null)"
      >
        {{ t('Toutes', 'All') }}
      </button>
      @for (key of states; track key) {
        <button
          type="button"
          class="fl-chip"
          [attr.aria-pressed]="state() === key"
          (click)="state.set(key)"
        >
          {{ labels.state(key) }}
        </button>
      }
    </div>
    @if (fleet()) {
      <ul>
        @for (car of shown(); track car.id) {
          <li>
            <a class="fl-sheet" [routerLink]="office.page('fleet', car.id)">
              <span class="photo">
                <fl-car-photo
                  [photo]="car.photoKey"
                  [body]="car.body"
                  [paint]="car.paint"
                  sizes="(max-width: 620px) 92vw, 320px"
                />
                <span class="fl-glass fl-state" [attr.data-state]="car.state">{{
                  labels.state(car.state)
                }}</span>
              </span>
              <span class="who"
                ><strong>{{ car.name }}</strong> <fl-plate [plate]="car.plate"
              /></span>
              <span class="fl-quiet"
                >{{ car.className }}{{ car.modelYear ? ', ' + car.modelYear : '' }},
                {{ labels.fuel(car.fuel) }}, {{ labels.gearbox(car.gearbox) }}</span
              >
              <span class="fl-num km"><fl-icon name="meter" />{{ format.km(car.odometerKm) }}</span>
              <span class="todo">
                @if (car.maintenance !== 'Fine') {
                  <span class="fl-state" [attr.data-state]="car.maintenance">{{
                    car.maintenance === 'Overdue'
                      ? t('Entretien dépassé', 'Maintenance overdue')
                      : t('Entretien bientôt', 'Maintenance soon')
                  }}</span>
                }
                @if (car.openDamages) {
                  <span class="fl-state" data-state="Alert">{{
                    i18n.count(
                      car.openDamages,
                      ['dégât ouvert', 'dégâts ouverts'],
                      ['open damage', 'open damages']
                    )
                  }}</span>
                }
                @if (papersSoon(car)) {
                  <span class="fl-state" data-state="Soon">{{
                    t('Papier à renouveler', 'Paper to renew')
                  }}</span>
                }
              </span>
            </a>
          </li>
        } @empty {
          <li class="fl-empty">{{ t('Aucune voiture ne correspond.', 'No car matches.') }}</li>
        }
      </ul>
    } @else {
      <div class="fl-loading"></div>
    }
  `,
  styles: `
    .filters {
      margin-bottom: 20px;
    }
    .filters input {
      width: 250px;
    }
    .filters b {
      margin-left: 5px;
      font-weight: 500;
      opacity: 0.75;
    }
    ul {
      display: grid;
      grid-template-columns: repeat(auto-fill, minmax(min(100%, 264px), 1fr));
      gap: 18px;
      margin: 0;
      padding: 0;
      list-style: none;
    }
    li a {
      display: grid;
      gap: 5px;
      align-content: start;
      height: 100%;
      padding: 9px 9px 15px;
      color: inherit;
      text-decoration: none;
      transition:
        translate 0.3s var(--fl-soft),
        box-shadow 0.3s;
    }
    li a:hover {
      box-shadow:
        var(--fl-pane-edge),
        0 30px 44px -26px rgb(11 59 70 / 0.62);
      translate: 0 -4px;
    }
    .photo {
      position: relative;
      display: block;
      margin-bottom: 8px;
    }
    .photo .fl-state {
      position: absolute;
      top: 9px;
      left: 9px;
      padding: 4px 12px 4px 9px;
      border-radius: 999px;
      font-size: 14px;
    }
    a > :not(.photo) {
      padding-inline: 8px;
    }
    .who {
      display: grid;
      gap: 5px;
      justify-items: start;
    }
    fl-plate {
      margin: 0;
    }
    strong {
      font: 720 19px/1.2 var(--fl-display);
    }
    .fl-quiet {
      font-size: 15px;
      line-height: 1.4;
    }
    .km {
      display: flex;
      gap: 8px;
      align-items: center;
      font-weight: 600;
    }
    .km fl-icon {
      width: 18px;
      height: 18px;
      color: #1784c4;
    }
    .todo {
      display: grid;
      gap: 3px;
      font-size: 14.5px;
    }
  `,
})
export default class Fleet {
  private readonly drawer = inject(Drawer);
  private readonly injector = inject(Injector);
  private readonly router = inject(Router);
  protected readonly i18n = inject(I18n);
  protected readonly t = this.i18n.t;
  protected readonly format = inject(Format);
  protected readonly labels = inject(Labels);
  protected readonly office = inject(Office);

  protected readonly states: VehicleState[] = ['Free', 'OnTheRoad', 'Workshop', 'Gone'];
  protected readonly state = signal<VehicleState | null>(null);
  protected readonly search = signal('');
  protected readonly fleet = kept(
    httpResource<FleetVehicle[]>(() =>
      this.office.slug()
        ? { url: this.office.api('vehicles'), params: { gone: this.state() === 'Gone' } }
        : undefined,
    ),
  );
  protected readonly shown = computed(() => {
    const words = this.search().trim().toLowerCase();
    return (this.fleet() ?? []).filter(
      (car) =>
        (this.state() ? car.state === this.state() : car.state !== 'Gone') &&
        `${car.name} ${car.plate}`.toLowerCase().includes(words),
    );
  });

  constructor() {
    pageTitle(() => this.t('Parc', 'Fleet'));
  }

  protected papersSoon = (car: FleetVehicle) =>
    car.state !== 'Gone' &&
    (!car.papersValidUntil || Date.parse(car.papersValidUntil) < Date.now() + 30 * 86_400_000);

  protected async add(): Promise<void> {
    const id = await this.drawer.open<null, string>(NewVehiclePanel, null, this.injector);
    if (id) await this.router.navigate(this.office.page('fleet', id));
  }
}
