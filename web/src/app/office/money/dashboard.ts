import { httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { kept } from '../../core/api';
import type {
  DashboardDto,
  FleetVehicle,
  TodayDto,
  VehicleFigures,
  WorkshopDto,
} from '../../core/api.types';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { Labels } from '../../core/labels';
import { pageTitle } from '../../core/page-title';
import { Bars } from '../../ui/bars';
import { CarPhoto } from '../../ui/car-photo';
import { Icon, IconName } from '../../ui/icon';
import { MonthTurn } from '../../ui/month-turn';
import { Plate } from '../../ui/plate';
import { Office } from '../office';
import { YearChart } from './year-chart';

const ORDERS = {
  left: (car: VehicleFigures) => car.revenueMillimes - car.costMillimes,
  revenue: (car: VehicleFigures) => car.revenueMillimes,
  cost: (car: VehicleFigures) => car.costMillimes,
  occupancy: (car: VehicleFigures) => car.occupancy,
};
type Order = keyof typeof ORDERS;
const FEW = 8;

/** What the month brought in, what it cost, what waits for a decision, and which cars earn their place. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Bars, CarPhoto, Icon, MonthTurn, Plate, RouterLink, YearChart],
  template: `
    <div class="fl-page-head">
      <div>
        <h1>{{ t('Tableau de bord', 'Dashboard') }}</h1>
      </div>
      <fl-month-turn [(month)]="month" />
    </div>
    @if (data(); as d) {
      <div class="board">
        <section class="fl-sheet result">
          <h2>{{ t('Il reste ce mois-ci', 'Left this month') }}</h2>
          <p class="sum fl-num">{{ format.dinars(d.revenueMillimes - d.expensesMillimes) }}</p>
          <div class="split" aria-hidden="true">
            <i class="in" [style.flex]="d.revenueMillimes"></i
            ><i class="out" [style.flex]="d.expensesMillimes"></i>
          </div>
          <dl>
            <div>
              <dt><i class="in"></i>{{ t('Recettes, hors taxes', 'Revenue, net of taxes') }}</dt>
              <dd class="fl-num">{{ format.dinars(d.revenueMillimes) }}</dd>
              <dd class="change">{{ change(d.revenueMillimes, before()?.revenueMillimes) }}</dd>
            </div>
            <div>
              <dt><i class="out"></i>{{ t('Dépenses', 'Expenses') }}</dt>
              <dd class="fl-num">{{ format.dinars(d.expensesMillimes) }}</dd>
              <dd class="change">{{ change(d.expensesMillimes, before()?.expensesMillimes) }}</dd>
            </div>
          </dl>
        </section>
        <section class="fl-sheet use">
          <h2>{{ t('Voitures louées', 'Cars rented') }}</h2>
          <div class="ring">
            <svg viewBox="0 0 120 120" aria-hidden="true">
              <circle cx="60" cy="60" r="50" />
              <circle
                class="part"
                cx="60"
                cy="60"
                r="50"
                pathLength="100"
                [style.stroke-dasharray]="d.occupancy * 100 + ' 100'"
              />
            </svg>
            <strong class="fl-num">{{ format.percent(d.occupancy) }}</strong>
          </div>
          <p>
            {{ i18n.count(d.rentals, ['location', 'locations'], ['rental', 'rentals']) }}
            {{ t('de', 'of') }} {{ format.number(d.averageDays, 0, 1) }}
            {{ t('jours en moyenne', 'days on average') }},
            {{
              i18n.count(
                d.cancellations,
                ['annulation', 'annulations'],
                ['cancellation', 'cancellations']
              )
            }}
          </p>
        </section>
        <section class="fl-sheet todo">
          <h2>{{ t('À faire maintenant', 'To do now') }}</h2>
          <ul>
            @for (job of jobs(); track job.icon) {
              <li>
                <a [routerLink]="office.page(job.page)" [class.none]="!job.count">
                  <fl-icon [name]="job.icon" /><span>{{ job.name }}</span
                  ><b class="fl-num">{{ job.count }}</b>
                </a>
              </li>
            }
          </ul>
        </section>
        <section class="fl-sheet year">
          <h2>{{ t('Douze mois, en dinars', 'Twelve months, in dinars') }}</h2>
          <fl-year-chart [months]="d.year" />
        </section>
        <section class="fl-sheet state">
          <h2>{{ t('À reverser à l’État', 'To pay to the State') }}</h2>
          <dl class="fl-facts">
            <dt>{{ t('TVA du mois', 'VAT of the month') }}</dt>
            <dd class="fl-num">{{ format.money(d.vatMillimes) }}</dd>
            <dt>{{ t('Prélèvement par jour loué', 'Levy per rental day') }}</dt>
            <dd class="fl-num">{{ format.money(d.levyMillimes) }}</dd>
          </dl>
          <h2>{{ t('Dépenses du mois', 'Expenses of the month') }}</h2>
          @if (expenses().length) {
            <fl-bars [rows]="expenses()" />
          } @else {
            <p class="fl-quiet">{{ t('Aucune dépense notée.', 'No expense recorded.') }}</p>
          }
        </section>
        <section class="fl-sheet cars">
          <div class="fl-row fl-spread">
            <h2>{{ t('Chaque voiture, ce mois-ci', 'Each car, this month') }}</h2>
            <label class="fl-label"
              >{{ t('Trier par', 'Sort by') }}
              <select #by class="fl-input" (change)="sort(by.value)">
                <option value="left">{{ t('ce qui reste', 'what is left') }}</option>
                <option value="revenue">{{ t('ce qu’elle rapporte', 'what it earns') }}</option>
                <option value="cost">{{ t('ce qu’elle coûte', 'what it costs') }}</option>
                <option value="occupancy">{{ t('temps louée', 'time rented') }}</option>
              </select></label
            >
          </div>
          <div
            class="scroll"
            tabindex="0"
            role="group"
            [attr.aria-label]="t('Tableau, défilable', 'Table, scrollable')"
          >
            <table class="fl-table">
              <thead>
                <tr>
                  <th>{{ t('Voiture', 'Car') }}</th>
                  <th class="right">{{ t('Rapporte', 'Earns') }}</th>
                  <th class="right">{{ t('Coûte', 'Costs') }}</th>
                  <th class="right">{{ t('Reste', 'Left') }}</th>
                  <th>{{ t('Louée', 'Rented') }}</th>
                </tr>
              </thead>
              <tbody>
                @for (car of cars(); track car.vehicleId) {
                  <tr>
                    <td>
                      <span class="car">
                        @if (fleet().get(car.vehicleId); as known) {
                          <fl-car-photo
                            [photo]="known.photoKey"
                            [body]="known.body"
                            [paint]="known.paint"
                            sizes="76px"
                          />
                        }
                        <span
                          ><a class="fl-link" [routerLink]="office.page('fleet', car.vehicleId)">{{
                            car.name
                          }}</a
                          ><br /><fl-plate [plate]="car.plate"
                        /></span>
                      </span>
                    </td>
                    <td class="right">{{ format.dinars(car.revenueMillimes) }}</td>
                    <td class="right">{{ format.dinars(car.costMillimes) }}</td>
                    <td class="right">
                      <strong>{{ format.dinars(car.revenueMillimes - car.costMillimes) }}</strong>
                    </td>
                    <td class="busy">
                      <span class="fl-gauge" aria-hidden="true"
                        ><i [style.width.%]="car.occupancy * 100"></i></span
                      >{{ format.percent(car.occupancy) }}
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
          @if (d.vehicles.length > few) {
            <button type="button" class="fl-link" (click)="all.set(!all())">
              {{
                all()
                  ? t('Montrer moins', 'Show fewer')
                  : t('Montrer les', 'Show the') +
                    ' ' +
                    d.vehicles.length +
                    ' ' +
                    t('voitures', 'cars')
              }}
            </button>
          }
        </section>
        <section class="fl-sheet kinds">
          <h2>{{ t('Part du temps louée, par catégorie', 'Share of time rented, by class') }}</h2>
          <fl-bars [rows]="classes()" [full]="1" />
        </section>
      </div>
    } @else {
      <div class="fl-loading"></div>
    }
  `,
  styleUrl: './dashboard.scss',
})
export default class Dashboard {
  protected readonly i18n = inject(I18n);
  protected readonly t = this.i18n.t;
  protected readonly format = inject(Format);
  private readonly labels = inject(Labels);
  protected readonly office = inject(Office);
  protected readonly month = signal(this.format.today().slice(0, 7));
  protected readonly data = kept(
    httpResource<DashboardDto>(() =>
      this.office.slug()
        ? { url: this.office.api('dashboard'), params: { month: this.month() } }
        : undefined,
    ),
  );
  private readonly today = kept(
    httpResource<TodayDto>(() => (this.office.slug() ? this.office.api('today') : undefined)),
  );
  private readonly workshop = kept(
    httpResource<WorkshopDto>(() => (this.office.slug() ? this.office.api('workshop') : undefined)),
  );
  private readonly vehicles = kept(
    httpResource<FleetVehicle[]>(() =>
      this.office.slug() ? this.office.api('vehicles') : undefined,
    ),
  );
  protected readonly fleet = computed(() => new Map(this.vehicles()?.map((car) => [car.id, car])));

  /** The month before the one shown, when the year of the chart reaches it. */
  protected readonly before = computed(() => {
    const year = this.data()?.year ?? [];
    return year[year.findIndex((row) => row.month.slice(0, 7) === this.month()) - 1];
  });

  protected change(now: number, before?: number): string {
    if (!before) return '';
    const share = (now - before) / before;
    const words = this.t('par rapport au mois d’avant', 'compared with the month before');
    return `${share >= 0 ? '+' : '−'}${this.format.percent(Math.abs(share))} ${words}`;
  }

  protected readonly jobs = computed(() => {
    const [today, workshop] = [this.today(), this.workshop()];
    const job = (icon: IconName, name: string, page: string, count = 0) => ({
      icon,
      name,
      page,
      count,
    });
    return [
      job('bell', this.t('Alertes ouvertes', 'Open alerts'), 'alerts', today?.openAlerts),
      job('clock', this.t('Clients en retard', 'Late customers'), 'today', today?.late.length),
      job(
        'wrench',
        this.t('Voitures à entretenir', 'Cars to maintain'),
        'workshop',
        new Set(workshop?.due.map((item) => item.vehicleId)).size,
      ),
      job(
        'car',
        this.t('Dégâts à réparer', 'Damage to repair'),
        'workshop',
        workshop?.damages.length,
      ),
      job(
        'paper',
        this.t('Papiers à renouveler', 'Papers to renew'),
        'workshop',
        workshop?.papers.length,
      ),
    ].sort((a, b) => Number(b.count > 0) - Number(a.count > 0));
  });

  protected readonly few = FEW;
  protected readonly all = signal(false);
  private readonly order = signal<Order>('left');
  protected sort = (by: string) => this.order.set(by as Order);
  protected readonly cars = computed(() => {
    const value = ORDERS[this.order()];
    const cars = [...this.data()!.vehicles].sort((a, b) => value(b) - value(a));
    return this.all() ? cars : cars.slice(0, FEW);
  });

  protected readonly classes = computed(() =>
    this.data()!.classes.map((row) => ({
      name: row.className,
      value: row.rate,
      words: this.format.percent(row.rate),
    })),
  );
  protected readonly expenses = computed(() =>
    this.data()!
      .expenses.map((row) => ({
        name: this.labels.expense(row.category),
        value: row.amountMillimes,
        words: this.format.dinars(row.amountMillimes),
      }))
      .sort((a, b) => b.value - a.value),
  );

  constructor() {
    pageTitle(() => this.t('Tableau de bord', 'Dashboard'));
  }
}
