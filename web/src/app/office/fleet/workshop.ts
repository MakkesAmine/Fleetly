import type { ComponentType } from '@angular/cdk/portal';
import { httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, Injector } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButton } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { Api, kept } from '../../core/api';
import type {
  CalendarLine,
  DamageCaseDto,
  DueItem,
  FleetVehicle,
  WorkshopDto,
} from '../../core/api.types';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { Labels } from '../../core/labels';
import { Live } from '../../core/live';
import { pageTitle } from '../../core/page-title';
import { CarPhoto } from '../../ui/car-photo';
import { Drawer } from '../../ui/drawer';
import { Plate } from '../../ui/plate';
import { Say } from '../../ui/say';
import { BlockPanel, BlockRequestData } from '../calendar/block-panel';
import { Office } from '../office';
import { DamageData, DamagePanel } from './damage-panel';
import { Due } from './due';
import { MaintenanceData, MaintenancePanel } from './maintenance-panel';

/** What the mechanic needs: cars here now, what is due, papers that end, damage to repair. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CarPhoto, Due, MatButton, Plate, RouterLink],
  template: `
    <div class="fl-page-head">
      <div>
        <h1>{{ t('Atelier', 'Workshop') }}</h1>
      </div>
    </div>
    @if (workshop(); as w) {
      <section class="fl-sheet">
        <h2>{{ t("À l'atelier et prévu", 'In the workshop and planned') }}</h2>
        <ul class="fl-lanes">
          @for (block of w.blocks; track block.id) {
            @let car = cars().get(block.vehicleId);
            <li class="line">
              @if (car) {
                <fl-car-photo
                  [photo]="car.photoKey"
                  [body]="car.body"
                  [paint]="car.paint"
                  sizes="112px"
                />
              }
              <span>
                <a class="fl-link" [routerLink]="office.page('fleet', block.vehicleId)">{{
                  car?.name
                }}</a>
                @if (car) {
                  <fl-plate [plate]="car.plate" />
                }
                <br />
                <span
                  class="fl-state"
                  [attr.data-state]="block.kind === 'Damage' ? 'Alert' : 'Workshop'"
                  >{{ block.title }}</span
                >
              </span>
              <span class="fl-num"
                >{{ format.moment(block.startsAt) }}<br />{{ t('au', 'to') }}
                {{ format.moment(block.endsAt) }}</span
              >
              <span class="fl-row">
                @if (block.kind === 'Maintenance') {
                  <button matButton="outlined" (click)="finish(block)">
                    {{ t('Entretien fait', 'Maintenance done') }}
                  </button>
                }
                <button matButton (click)="release(block)">
                  {{ t('La voiture est prête', 'The car is ready') }}
                </button>
              </span>
            </li>
          } @empty {
            <li class="fl-empty">
              {{ t("Aucune voiture à l'atelier.", 'No car in the workshop.') }}
            </li>
          }
        </ul>
      </section>
      <section class="fl-sheet">
        <h2>{{ t('Entretiens à faire', 'Maintenance to do') }}</h2>
        <ul class="fl-lanes">
          @for (group of due(); track group.vehicleId) {
            <li class="line">
              @if (cars().get(group.vehicleId); as car) {
                <fl-car-photo
                  [photo]="car.photoKey"
                  [body]="car.body"
                  [paint]="car.paint"
                  sizes="112px"
                />
              }
              <span
                ><a class="fl-link" [routerLink]="office.page('fleet', group.vehicleId)">{{
                  group.name
                }}</a>
                <fl-plate [plate]="group.plate"
              /></span>
              <span>
                @for (item of group.items; track item.task) {
                  {{ labels.task(item.task) }}{{ t(' :', ':') }} <fl-due [due]="item.due" /><br />
                }
              </span>
              <span class="fl-row">
                <button matButton="outlined" (click)="plan(group)">
                  {{ t('Prévoir', 'Plan') }}
                </button>
                <button matButton (click)="done(group)">{{ t('Fait', 'Done') }}</button>
              </span>
            </li>
          } @empty {
            <li class="fl-empty">
              {{ t('Tout le parc est à jour.', 'The whole fleet is up to date.') }}
            </li>
          }
        </ul>
      </section>
      <div class="sides">
        <section class="fl-sheet">
          <h2>{{ t('Dégâts à réparer', 'Damage to repair') }}</h2>
          <ul class="fl-lanes tight">
            @for (damage of w.damages; track damage.id) {
              <li class="fl-row fl-spread">
                <span>
                  <a class="fl-link" [routerLink]="office.page('fleet', damage.vehicleId)">{{
                    damage.vehicleName
                  }}</a>
                  <fl-plate [plate]="damage.plate" />
                  <span class="fl-state" [attr.data-state]="damage.status">{{
                    labels.damageCase(damage.status)
                  }}</span><br />
                  {{ damage.description }}
                </span>
                <span class="fl-row">
                  @if (damage.status === 'Open') {
                    <button type="button" class="fl-link" (click)="repair(damage)">
                      {{ t('Faire réparer', 'Have it repaired') }}
                    </button>
                  }
                  <button type="button" class="fl-link" (click)="open(damage)">
                    {{ t('Ouvrir', 'Open') }}
                  </button>
                </span>
              </li>
            } @empty {
              <li class="fl-quiet">{{ t('Aucun dégât en attente.', 'No damage waiting.') }}</li>
            }
          </ul>
        </section>
        <section class="fl-sheet">
          <h2>{{ t('Papiers qui se terminent', 'Papers coming to an end') }}</h2>
          <ul class="fl-lanes tight">
            @for (paper of w.papers; track $index) {
              <li class="fl-row fl-spread">
                <span
                  ><a class="fl-link" [routerLink]="office.page('fleet', paper.vehicleId)">{{
                    paper.vehicleName
                  }}</a>
                  <fl-plate [plate]="paper.plate" /><br />{{
                    paper.kind
                      ? labels.paper(paper.kind)
                      : t(
                          'Fin de la durée de location autorisée',
                          'End of the authorized rental life'
                        )
                  }}</span
                >
                <span class="fl-num">{{ format.shortDay(paper.expiresOn) }}</span>
              </li>
            } @empty {
              <li class="fl-quiet">
                {{
                  t(
                    'Tous les papiers sont valables plus d’un mois.',
                    'All papers are valid for more than a month.'
                  )
                }}
              </li>
            }
          </ul>
        </section>
      </div>
    } @else {
      <div class="fl-loading"></div>
    }
  `,
  styles: `
    section {
      margin-bottom: 18px;
    }
    h2 {
      font-size: 22px;
    }
    .line {
      display: grid;
      grid-template-columns: 112px minmax(190px, 1fr) minmax(0, 1.4fr) auto;
      gap: 12px 22px;
      align-items: center;
    }
    .sides {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(min(100%, 400px), 1fr));
      gap: 0 18px;
    }
    @media (max-width: 860px) {
      .line {
        grid-template-columns: 72px 1fr;
      }
      .line > :nth-child(n + 3) {
        grid-column: 2;
      }
    }
  `,
})
export default class Workshop {
  private readonly i18n = inject(I18n);
  private readonly api = inject(Api);
  private readonly say = inject(Say);
  private readonly drawer = inject(Drawer);
  private readonly injector = inject(Injector);
  protected readonly t = this.i18n.t;
  protected readonly format = inject(Format);
  protected readonly labels = inject(Labels);
  protected readonly office = inject(Office);

  private readonly resource = httpResource<WorkshopDto>(() =>
    this.office.slug() ? this.office.api('workshop') : undefined,
  );
  protected readonly workshop = kept(this.resource);
  private readonly fleet = kept(
    httpResource<FleetVehicle[]>(() =>
      this.office.slug() ? this.office.api('vehicles') : undefined,
    ),
  );
  protected readonly cars = computed(() => new Map(this.fleet()?.map((car) => [car.id, car])));
  /** One line per car: the garage does everything in one visit. */
  protected readonly due = computed(() => {
    const groups = new Map<
      string,
      { vehicleId: string; name: string; plate: string; items: DueItem[] }
    >();
    for (const item of this.workshop()?.due ?? []) {
      const group = groups.get(item.vehicleId) ?? {
        vehicleId: item.vehicleId,
        name: item.vehicleName,
        plate: item.plate,
        items: [],
      };
      group.items.push(item);
      groups.set(item.vehicleId, group);
    }
    return [...groups.values()];
  });

  constructor() {
    pageTitle(() => this.t('Atelier', 'Workshop'));
    inject(Live)
      .calendar.pipe(takeUntilDestroyed())
      .subscribe(() => this.resource.reload());
  }

  private async panel<D>(panel: ComponentType<unknown>, data: D): Promise<void> {
    const done = await this.drawer.open<D, string>(panel, data, this.injector);
    if (!done) return;
    this.say.done(done);
    this.resource.reload();
  }

  private readonly itemsOf = (vehicleId: string) =>
    this.due().find((group) => group.vehicleId === vehicleId)?.items ?? [];

  private async record(vehicleId: string, blockId?: string): Promise<void> {
    const car = this.cars().get(vehicleId);
    if (!car) return;
    const due = this.itemsOf(vehicleId);
    await this.panel<MaintenanceData>(MaintenancePanel, {
      vehicleId,
      car,
      odometerKm: car.odometerKm,
      tasks: due.map((item) => item.task),
      due,
      blockId,
    });
  }

  protected finish = (block: CalendarLine) => this.record(block.vehicleId, block.id);
  protected done = (group: { vehicleId: string }) => this.record(group.vehicleId);

  protected async open(damage: DamageCaseDto): Promise<void> {
    const car = this.cars().get(damage.vehicleId);
    if (car) await this.panel<DamageData>(DamagePanel, { damage, car });
  }

  protected async plan(group: { vehicleId: string; items: DueItem[] }): Promise<void> {
    const car = this.cars().get(group.vehicleId);
    if (!car) return;
    await this.panel<BlockRequestData>(BlockPanel, {
      vehicleId: group.vehicleId,
      car,
      kind: 'Maintenance',
      title: group.items
        .map((item) => this.labels.task(item.task))
        .join(', ')
        .slice(0, 120),
    });
  }

  protected async repair(damage: DamageCaseDto): Promise<void> {
    const car = this.cars().get(damage.vehicleId);
    if (!car) return;
    await this.panel<BlockRequestData>(BlockPanel, {
      vehicleId: damage.vehicleId,
      car,
      kind: 'Damage',
      title: damage.description.slice(0, 120),
      damageCaseId: damage.id,
    });
  }

  protected async release(block: CalendarLine): Promise<void> {
    if (
      await this.say.after(
        this.api.delete(this.office.api(`blocks/${block.id}`)),
        this.t('La voiture est de nouveau libre.', 'The car is free again.'),
      )
    )
      this.resource.reload();
  }
}
