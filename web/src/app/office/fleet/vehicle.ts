import type { ComponentType } from '@angular/cdk/portal';
import { NgTemplateOutlet } from '@angular/common';
import { httpResource } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  Injector,
  input,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButton } from '@angular/material/button';
import { MatMenu, MatMenuItem, MatMenuTrigger } from '@angular/material/menu';
import { RouterLink } from '@angular/router';
import { Api, kept } from '../../core/api';
import type {
  DamageCaseDto,
  LeaveResult,
  MaintenanceTask,
  PlanDto,
  VehicleDetail,
  VehicleDocumentKind,
  VehicleStatus,
} from '../../core/api.types';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { keysOf, Labels } from '../../core/labels';
import { Live } from '../../core/live';
import { pageTitle } from '../../core/page-title';
import { Ask } from '../../ui/ask';
import { Bars } from '../../ui/bars';
import { CarPhoto } from '../../ui/car-photo';
import { CarPlan } from '../../ui/car-plan';
import { Drawer } from '../../ui/drawer';
import { Icon } from '../../ui/icon';
import { Plate } from '../../ui/plate';
import { Say } from '../../ui/say';
import { BlockPanel, BlockRequestData } from '../calendar/block-panel';
import { Office } from '../office';
import { DamageData, DamagePanel } from './damage-panel';
import { Due } from './due';
import { IntervalData, IntervalPanel } from './interval-panel';
import { LookPanel } from './look-panel';
import { MaintenanceData, MaintenancePanel } from './maintenance-panel';
import { OdometerPanel } from './odometer-panel';
import { PaperData, PaperPanel } from './paper-panel';

const DAY = 86_400_000;
const TABS = ['summary', 'care', 'body', 'papers', 'rentals'] as const;
type Tab = (typeof TABS)[number];

/** The record of one car: its photo and what it is at the top, then one tab per question. */

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    Bars,
    CarPhoto,
    CarPlan,
    Due,
    Icon,
    MatButton,
    MatMenu,
    MatMenuItem,
    MatMenuTrigger,
    NgTemplateOutlet,
    Plate,
    RouterLink,
  ],
  templateUrl: './vehicle.html',
  styleUrl: './vehicle.scss',
})
export default class Vehicle {
  protected readonly i18n = inject(I18n);
  private readonly api = inject(Api);
  private readonly ask = inject(Ask);
  private readonly say = inject(Say);
  private readonly drawer = inject(Drawer);
  private readonly injector = inject(Injector);
  protected readonly t = this.i18n.t;
  protected readonly format = inject(Format);
  protected readonly labels = inject(Labels);
  protected readonly office = inject(Office);
  readonly id = input.required<string>();
  readonly tab = input<string>();

  private readonly url = (path = '') => this.office.api(`vehicles/${this.id()}${path}`);
  protected readonly resource = httpResource<VehicleDetail>(() =>
    this.office.slug() ? this.url() : undefined,
  );
  protected readonly detail = kept(this.resource);
  protected readonly shown = computed<Tab>(
    () => TABS.find((tab) => tab === this.tab()) ?? 'summary',
  );

  /** Each paper with the share of its life that has passed. */
  protected readonly papers = computed(() =>
    keysOf.papers.map((kind) => {
      const paper = this.detail()?.papers.find((paper) => paper.kind === kind);
      const [from, to] = [Date.parse(paper?.issuedOn ?? ''), Date.parse(paper?.expiresOn ?? '')];
      const days = Math.ceil((to - Date.now()) / DAY);
      const level = !paper || days < 0 ? 'Overdue' : days < 30 ? 'Soon' : 'Fine';
      const used = Math.min(100, Math.max(0, ((Date.now() - from) / (to - from)) * 100));
      return { kind, paper, days, level, used };
    }),
  );

  /** Each job with the share of its interval that is used, by the road or by the calendar. */
  protected readonly plan = computed(() =>
    (this.detail()?.plan ?? [])
      .map((row) => {
        const { remainingKm, remainingDays } = row.due;
        const used = Math.max(
          row.everyKm && remainingKm !== null ? 1 - remainingKm / row.everyKm : 0,
          row.everyMonths && remainingDays !== null
            ? 1 - remainingDays / (row.everyMonths * 30.4)
            : 0,
        );
        return { ...row, used: Math.min(1, Math.max(0, used)) * 100 };
      })
      .sort((a, b) => b.used - a.used),
  );

  protected readonly notes = computed(() => {
    const detail = this.detail();
    if (!detail) return [];
    return [
      ...detail.damages
        .filter((damage) => damage.status !== 'Closed')
        .map((damage) => ({
          tab: 'body',
          level: 'Alert',
          words: `${this.t('Dégât', 'Damage')}${this.t(' :', ':')} ${damage.description}`,
        })),
      ...this.papers()
        .filter((row) => row.level !== 'Fine')
        .map((row) => ({
          tab: 'papers',
          level: row.level,
          words: `${this.labels.paper(row.kind)} ${
            !row.paper
              ? this.t('manquante', 'missing')
              : row.days < 0
                ? this.t('expirée', 'expired')
                : `${this.t('à renouveler avant le', 'to renew before')} ${this.format.shortDay(row.paper.expiresOn)}`
          }`,
        })),
      ...this.plan()
        .filter((row) => row.due.level !== 'Fine')
        .map((row) => ({
          tab: 'care',
          level: row.due.level,
          words: `${this.labels.task(row.task)} ${
            row.due.level === 'Overdue'
              ? this.t('à faire maintenant', 'to do now')
              : this.t('à prévoir', 'to plan')
          }`,
        })),
    ];
  });

  protected readonly tabs = computed(() => {
    const count = (tab: Tab) => this.notes().filter((note) => note.tab === tab);
    const tab = (key: Tab, name: string, notes = count(key)) => ({
      key,
      name,
      count: notes.length,
      alert: notes.some((note) => note.level !== 'Soon'),
    });
    return [
      tab('summary', this.t('Aperçu', 'Summary')),
      tab('care', this.t('Entretien', 'Maintenance')),
      tab('body', this.t('État et dégâts', 'Condition and damage')),
      tab('papers', this.t('Papiers', 'Papers')),
      tab('rentals', this.t('Locations', 'Rentals')),
    ];
  });

  protected readonly money = computed(() => {
    const { revenueMillimes, costMillimes } = this.detail()!.money!;
    return [
      {
        name: this.t('A rapporté', 'Earned'),
        value: revenueMillimes,
        words: this.format.dinars(revenueMillimes),
      },
      {
        name: this.t('A coûté', 'Cost'),
        value: costMillimes,
        words: this.format.dinars(costMillimes),
      },
    ];
  });

  constructor() {
    pageTitle(() => this.detail()?.vehicle.name ?? this.t('Voiture', 'Car'));
    inject(Live)
      .calendar.pipe(takeUntilDestroyed())
      .subscribe(() => this.resource.reload());
  }

  /** The log also holds jobs of another time, kept with the word of that time. */
  protected task = (task: string) =>
    keysOf.tasks.includes(task as MaintenanceTask)
      ? this.labels.task(task as MaintenanceTask)
      : task;

  private async panel<D>(
    panel: ComponentType<unknown>,
    data: D,
    how: 'open' | 'pop' = 'open',
  ): Promise<void> {
    const done = await this.drawer[how]<D, string>(panel, data, this.injector);
    if (!done) return;
    this.say.done(done);
    this.resource.reload();
  }

  private readonly car = () => this.detail()!.vehicle;
  protected renew = (kind: VehicleDocumentKind) =>
    this.panel<PaperData>(
      PaperPanel,
      {
        vehicleId: this.id(),
        car: this.car(),
        kind,
        previous: this.detail()!.papers.find((paper) => paper.kind === kind),
      },
      'pop',
    );
  protected interval = (row: PlanDto) =>
    this.panel<IntervalData>(IntervalPanel, { vehicleId: this.id(), car: this.car(), row }, 'pop');
  protected change = () => this.panel(LookPanel, this.car(), 'pop');
  protected correct = () => this.panel(OdometerPanel, this.car(), 'pop');
  protected openDamage = (damage: DamageCaseDto) =>
    this.panel<DamageData>(DamagePanel, { damage, car: this.car() });
  protected block = (kind: BlockRequestData['kind'], damage?: DamageCaseDto) =>
    this.panel<BlockRequestData>(BlockPanel, {
      vehicleId: this.id(),
      car: this.car(),
      kind,
      title: damage?.description.slice(0, 120),
      damageCaseId: damage?.id,
    });
  protected maintain(): Promise<void> {
    const { vehicle, plan } = this.detail()!;
    return this.panel<MaintenanceData>(MaintenancePanel, {
      vehicleId: vehicle.id,
      car: vehicle,
      odometerKm: vehicle.odometerKm,
      tasks: plan.filter((row) => row.due.level !== 'Fine').map((row) => row.task),
      due: plan,
    });
  }

  protected async leave(status: Exclude<VehicleStatus, 'Active'>): Promise<void> {
    const yes = await this.ask.confirm({
      title: this.t('Sortir cette voiture du parc ?', 'Remove this car from the fleet?'),
      text: this.t(
        'Elle ne pourra plus être louée. Son histoire, ses contrats et ses factures restent.',
        'It can no longer be rented. Its history, contracts and invoices stay.',
      ),
      yes: status === 'Sold' ? this.t('Vendue', 'Sold') : this.t('Retirée', 'Retired'),
      serious: true,
    });
    if (!yes) return;
    try {
      const { fleetLeft, legalMinimum } = await this.api.post<LeaveResult>(this.url('/leave'), {
        status,
      });
      this.say.done(
        fleetLeft < legalMinimum
          ? this.t(
              `Il reste ${fleetLeft} voitures : le minimum légal est de ${legalMinimum}.`,
              `${fleetLeft} cars left: the legal minimum is ${legalMinimum}.`,
            )
          : this.t('Voiture sortie du parc.', 'Car removed from the fleet.'),
      );
      this.resource.reload();
    } catch (error) {
      this.say.failed(error);
    }
  }
}
