import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import type { MaintenanceTask } from '../../core/api.types';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { Labels } from '../../core/labels';
import { Car } from '../../ui/car';
import { Icon } from '../../ui/icon';

// The starting intervals of a petrol car in the application. Each agency adapts them to the booklet of the maker.
const EVERY: [task: MaintenanceTask, km: number][] = [
  ['EngineOil', 10_000],
  ['CabinFilter', 15_000],
  ['AirFilter', 30_000],
  ['BrakePads', 30_000],
  ['Tyres', 40_000],
  ['SparkPlugs', 60_000],
  ['TimingBelt', 100_000],
];
const WARNING = 1_000;

/** Maintenance, tried rather than told: drive the car with the slider, and see what the garage has to do. */
@Component({
  selector: 'fl-care',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Car, Icon],
  template: `
    <div class="words">
      <h2>{{ t('L’entretien avant la panne', 'Maintenance before the breakdown') }}</h2>
      <p>
        {{
          t(
            'Faites rouler cette voiture. À chaque retour, le compteur relevé met à jour son plan d’entretien, sans rien ressaisir.',
            'Drive this car. At every return, the odometer reading updates its maintenance plan, with nothing to type again.'
          )
        }}
      </p>
      <div class="drive">
        <fl-car body="Sedan" paint="#2f7ea3" [rolling]="rolling()" />
        <output class="fl-num">{{ format.km(km()) }}</output>
        <input
          #road
          type="range"
          min="0"
          max="100000"
          step="500"
          [value]="km()"
          [attr.aria-label]="t('Kilomètres parcourus', 'Kilometres driven')"
          [attr.aria-valuetext]="format.km(km())"
          (input)="drive(+road.value)"
        />
      </div>
      <ul class="facts">
        <li>
          <fl-icon name="bell" />{{
            t(
              'Alerte 1 000 km ou un mois avant, selon ce qui arrive en premier.',
              'A warning 1,000 km or one month before, whichever comes first.'
            )
          }}
        </li>
        <li>
          <fl-icon name="planning" />{{
            t(
              'Le passage au garage prend sa place dans le calendrier : la voiture ne se loue plus ces jours-là.',
              'The visit to the garage takes its place in the calendar: the car is not rented on those days.'
            )
          }}
        </li>
        <li>
          <fl-icon name="paper" />{{
            t(
              'Assurance, vignette, visite technique et carte d’exploitation sont suivies de la même façon.',
              'Insurance, road tax, technical inspection and operating card are followed in the same way.'
            )
          }}
        </li>
      </ul>
    </div>
    <div class="fl-sheet plan">
      <h3>{{ t('Plan d’entretien', 'Maintenance plan') }}</h3>
      <ul>
        @for (row of plan(); track row.task) {
          <li [attr.data-level]="row.level">
            <span class="task">{{ labels.task(row.task) }}</span>
            <span class="next">
              @if (row.level === 'Overdue') {
                <button type="button" class="fl-link" (click)="done(row.task)">
                  {{ t('Marquer fait', 'Mark as done')
                  }}<span class="fl-visually-hidden"> {{ labels.task(row.task) }}</span>
                </button>
              } @else {
                {{ t('dans', 'in') }} {{ format.km(row.left) }}
              }
            </span>
            <span class="fl-gauge" [attr.data-level]="row.level"
              ><i [style.width.%]="row.used"></i
            ></span>
          </li>
        }
      </ul>
      <p class="verdict" aria-live="polite">
        @if (late()) {
          <span class="fl-state" data-state="Alert">{{
            i18n.count(late(), ['travail à faire', 'travaux à faire'], ['job to do', 'jobs to do'])
          }}</span>
        } @else {
          <span class="fl-state">{{ t('Voiture à jour', 'Car up to date') }}</span>
        }
      </p>
    </div>
  `,
  styles: `
    :host {
      display: grid;
      grid-template-columns: minmax(0, 1fr) minmax(0, 1.05fr);
      gap: 40px clamp(30px, 6vw, 110px);
      align-items: center;
      padding: clamp(48px, 7vw, 104px) var(--side);
      background: linear-gradient(180deg, transparent, var(--fl-azure-light) 30% 70%, transparent);
    }
    h2 {
      max-width: 15ch;
      font-size: clamp(29px, 3.4vw, 50px);
    }
    .words > p {
      max-width: 50ch;
      margin: 16px 0 22px;
      font-size: 18px;
    }
    .drive {
      display: grid;
      grid-template-columns: 190px 1fr;
      gap: 0 22px;
      align-items: end;
    }
    output {
      font: 780 clamp(30px, 3.6vw, 50px) / 1.1 var(--fl-display);
      font-stretch: 82%;
    }
    input {
      grid-column: 1 / -1;
      margin-top: 8px;
    }
    .facts {
      display: grid;
      gap: 12px;
      max-width: 54ch;
      margin: 26px 0 0;
      padding: 0;
      list-style: none;
    }
    .facts li {
      display: flex;
      gap: 13px;
    }
    .plan h3 {
      margin-bottom: 8px;
      font-size: 23px;
    }
    .plan ul {
      margin: 0;
      padding: 0;
      list-style: none;
    }
    .plan li {
      display: grid;
      grid-template-columns: 1fr auto;
      gap: 6px 16px;
      padding: 11px 0;
    }
    .task {
      font-weight: 620;
    }
    .next {
      color: #41545c;
      font-variant-numeric: tabular-nums;
    }
    .next button {
      padding: 0;
      color: var(--fl-petrol);
    }
    .fl-gauge {
      grid-column: 1 / -1;
    }
    .fl-gauge i {
      transition-duration: 0.15s;
    }
    .verdict {
      margin-top: 8px;
      padding-top: 14px;
      border-top: 2px dashed var(--fl-line);
    }
    @media (max-width: 900px) {
      :host {
        grid-template-columns: minmax(0, 1fr);
      }
    }
    @media (max-width: 480px) {
      .drive {
        grid-template-columns: 130px 1fr;
      }
    }
  `,
})
export class Care {
  protected readonly i18n = inject(I18n);
  protected readonly t = this.i18n.t;
  protected readonly format = inject(Format);
  protected readonly labels = inject(Labels);

  protected readonly km = signal(9_500);
  protected readonly rolling = signal(false);
  private readonly last = signal<Partial<Record<MaintenanceTask, number>>>({});
  protected readonly plan = computed(() =>
    EVERY.map(([task, every]) => {
      const driven = Math.max(0, this.km() - (this.last()[task] ?? 0));
      const left = every - driven;
      return {
        task,
        left,
        used: Math.min(100, (driven / every) * 100),
        level: left <= 0 ? 'Overdue' : left <= WARNING ? 'Soon' : 'Fine',
      };
    }),
  );
  protected readonly late = computed(
    () => this.plan().filter((row) => row.level === 'Overdue').length,
  );
  private stopping = 0;

  protected drive(km: number): void {
    // Going back in time forgets the work done later
    this.last.update((last) =>
      Object.fromEntries(Object.entries(last).filter(([, at]) => at <= km)),
    );
    this.km.set(km);
    this.rolling.set(true);
    clearTimeout(this.stopping);
    this.stopping = window.setTimeout(() => this.rolling.set(false), 400);
  }

  protected done = (task: MaintenanceTask) =>
    this.last.update((last) => ({ ...last, [task]: this.km() }));
}
