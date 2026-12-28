import type { ComponentType } from '@angular/cdk/portal';
import { httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, Injector } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { Api, kept } from '../../core/api';
import type { PricedClass, PricingRuleDto } from '../../core/api.types';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { pageTitle } from '../../core/page-title';
import { Ask } from '../../ui/ask';
import { Drawer } from '../../ui/drawer';
import { Say } from '../../ui/say';
import { Office } from '../office';
import { ClassPanel } from './class-panel';
import { RulePanel, WEEK } from './rule-panel';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButton],
  template: `
    <div class="fl-page-head">
      <div>
        <h1>{{ t('Prix', 'Prices') }}</h1>
        <p>
          {{
            t(
              'Prix par jour, hors taxes. La TVA, le prélèvement et le timbre s’ajoutent tout seuls.',
              'Prices per day, net of taxes. VAT, levy and stamp are added automatically.'
            )
          }}
        </p>
      </div>
      <button matButton="filled" (click)="open(editor, null)">
        {{ t('Ajouter une catégorie', 'Add a class') }}
      </button>
    </div>
    @for (row of classes(); track row.id) {
      <section>
        <header>
          <div>
            <h2>{{ row.name }}</h2>
            <p class="fl-quiet">
              {{ i18n.count(row.vehicles, ['voiture', 'voitures'], ['car', 'cars']) }},
              {{ t('caution', 'deposit') }} {{ format.dinars(row.depositMillimes) }},
              {{ t('conducteur de', 'driver aged') }} {{ row.minDriverAge }}
              {{ t('ans au moins,', 'or more,') }} {{ row.minLicenseYears }}
              {{ t('ans de permis', 'years of licence') }}
            </p>
            @if (!row.vehicles) {
              <button type="button" class="fl-link" (click)="drop(row)">
                {{ t('Supprimer la catégorie', 'Delete the class')
                }}<span class="fl-visually-hidden"> {{ row.name }}</span>
              </button>
            }
          </div>
          <b class="fl-num">{{ format.dinars(row.dailyRateMillimes) }}</b>
          <button matButton="outlined" (click)="open(editor, row)">
            {{ t('Modifier', 'Edit') }}
          </button>
          <button matButton (click)="open(adder, row)">
            {{ t('Ajouter un prix de saison', 'Add a season price') }}
          </button>
        </header>
        @if (row.rules.length) {
          <ul class="fl-lanes tight">
            @for (rule of row.rules; track rule.id) {
              <li>
                <strong>{{ rule.name }}</strong>
                <span
                  >{{ format.shortDay(rule.startsOn) }} {{ t('au', 'to') }}
                  {{ format.shortDay(rule.endsOn) }}</span
                >
                <span>{{ days(rule.weekdays) }}</span>
                <span class="fl-num">{{ format.money(rule.dailyRateMillimes) }}</span>
                <button type="button" class="fl-link" (click)="remove(rule)">
                  {{ t('Retirer', 'Remove')
                  }}<span class="fl-visually-hidden"> {{ rule.name }}</span>
                </button>
              </li>
            }
          </ul>
        }
      </section>
    } @empty {
      <div class="fl-loading"></div>
    }
  `,
  styles: `
    section {
      padding: 20px 0;
      border-bottom: 2px dashed var(--fl-line);
    }
    header {
      display: flex;
      flex-wrap: wrap;
      gap: 8px 18px;
      align-items: center;
    }
    header > div {
      flex: 1 1 320px;
    }
    h2 {
      font-size: 24px;
    }
    header b {
      font: 760 30px/1 var(--fl-display);
      font-stretch: 80%;
    }
    ul {
      margin-top: 8px;
    }
    li {
      display: grid;
      grid-template-columns: 1.2fr 1.4fr 1.4fr auto auto;
      gap: 6px 20px;
    }
    @media (max-width: 760px) {
      li {
        grid-template-columns: 1fr 1fr;
      }
    }
  `,
})
export default class Prices {
  private readonly api = inject(Api);
  private readonly ask = inject(Ask);
  private readonly say = inject(Say);
  private readonly drawer = inject(Drawer);
  private readonly injector = inject(Injector);
  protected readonly i18n = inject(I18n);
  protected readonly t = this.i18n.t;
  protected readonly format = inject(Format);
  private readonly office = inject(Office);
  protected readonly editor = ClassPanel;
  protected readonly adder = RulePanel;
  private readonly resource = httpResource<PricedClass[]>(() =>
    this.office.slug() ? this.office.api('classes') : undefined,
  );
  protected readonly classes = kept(this.resource);

  constructor() {
    pageTitle(() => this.t('Prix', 'Prices'));
  }

  protected days(mask: number): string {
    if (mask === 127) return this.t('tous les jours', 'every day');
    return WEEK.filter((item) => mask & item.bit)
      .map((item) => this.format.weekday(item.day))
      .join(', ');
  }

  protected async open(panel: ComponentType<unknown>, row: PricedClass | null): Promise<void> {
    const done = await this.drawer.pop<PricedClass | null, string>(panel, row, this.injector);
    if (!done) return;
    this.say.done(done);
    this.resource.reload();
  }

  protected async drop(row: PricedClass): Promise<void> {
    const yes = await this.ask.confirm({
      title: `${this.t('Supprimer', 'Delete')} « ${row.name} » ?`,
      text: this.t(
        'Aucune voiture ne l’utilise. Ses prix de saison partent avec elle.',
        'No car uses it. Its season prices go with it.',
      ),
      yes: this.t('Supprimer', 'Delete'),
      serious: true,
    });
    if (
      yes &&
      (await this.say.after(
        this.api.delete(this.office.api(`classes/${row.id}`)),
        this.t('Catégorie supprimée.', 'Class deleted.'),
      ))
    )
      this.resource.reload();
  }

  protected async remove(rule: PricingRuleDto): Promise<void> {
    const yes = await this.ask.confirm({
      title: `${this.t('Retirer le prix', 'Remove the price')} « ${rule.name} » ?`,
      text: this.t(
        'Les réservations déjà faites gardent leur prix.',
        'Reservations already made keep their price.',
      ),
      yes: this.t('Retirer', 'Remove'),
      serious: true,
    });
    if (
      yes &&
      (await this.say.after(
        this.api.delete(this.office.api(`rules/${rule.id}`)),
        this.t('Prix retiré.', 'Price removed.'),
      ))
    )
      this.resource.reload();
  }
}
