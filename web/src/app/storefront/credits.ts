import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { nameOf } from '../core/car-models';
import { I18n } from '../core/i18n';
import { publicPage } from '../core/page-title';
import { LanguageSwitch } from '../ui/language-switch';
import { Logo } from '../ui/logo';
import { PHOTO_CREDITS } from './photo-credits';

/** The authors of the photos. Their licences ask for a name, a link, and a word on what was changed. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [LanguageSwitch, Logo, RouterLink],
  template: `
    <header>
      <a routerLink="/"><fl-logo />Fleetly</a>
      <fl-language-switch />
    </header>
    <main>
      <h1>{{ t('Crédits des photos', 'Photo credits') }}</h1>
      <p>
        {{
          t(
            'Les photos des voitures viennent de Wikimedia Commons. Elles ont été recadrées et leurs plaques floutées ; elles restent sous leur licence d’origine. Elles montrent un modèle, pas la voiture exacte d’une agence. Les marques appartiennent à leurs propriétaires, sans lien avec ce site.',
            'The photos of the cars come from Wikimedia Commons. They were cropped and their plates blurred; they keep their original licence. They show a model, not the exact car of an agency. The brands belong to their owners, who have no link with this site.'
          )
        }}
      </p>
      <ul>
        @for (credit of credits; track credit.key) {
          <li>
            <img
              [src]="'/cars/' + credit.key + '-t.webp'"
              alt=""
              loading="lazy"
              width="320"
              height="180"
            />
            <span>
              <strong>{{ name(credit.key) }}</strong><br />
              <a [href]="credit.source" target="_blank" rel="noopener">{{ credit.title }}</a><br />
              {{ credit.author }},
              <a [href]="credit.licenceUrl" target="_blank" rel="noopener license">{{
                credit.licence
              }}</a>
            </span>
          </li>
        }
      </ul>
    </main>
  `,
  styles: `
    :host {
      display: block;
      padding: 20px clamp(18px, 4.6vw, 72px) 72px;
    }
    header {
      display: flex;
      justify-content: space-between;
      align-items: center;
    }
    header a {
      display: flex;
      gap: 10px;
      align-items: center;
      color: inherit;
      font: 800 26px/1 var(--fl-display);
      font-stretch: 122%;
      text-decoration: none;
    }
    fl-logo {
      width: 32px;
    }
    h1 {
      margin: 44px 0 14px;
      font-size: clamp(32px, 4.4vw, 58px);
    }
    p {
      max-width: 74ch;
    }
    ul {
      display: grid;
      grid-template-columns: repeat(auto-fill, minmax(min(100%, 390px), 1fr));
      gap: 22px 34px;
      margin: 34px 0 0;
      padding: 0;
      list-style: none;
    }
    li {
      display: grid;
      grid-template-columns: 132px minmax(0, 1fr);
      gap: 16px;
      align-items: center;
      font-size: 15px;
      line-height: 1.45;
      overflow-wrap: anywhere;
    }
    img {
      width: 132px;
      height: auto;
      border-radius: 10px;
    }
    strong {
      font-size: 17px;
    }
    li a {
      color: inherit;
    }
  `,
})
export default class Credits {
  protected readonly t = inject(I18n).t;
  protected readonly credits = PHOTO_CREDITS;
  protected readonly name = nameOf;

  constructor() {
    publicPage(() => ({
      title: this.t('Crédits des photos | Fleetly', 'Photo credits | Fleetly'),
      description: this.t(
        'Auteurs et licences des photos de voitures montrées sur Fleetly.',
        'Authors and licences of the car photos shown on Fleetly.',
      ),
    }));
  }
}
