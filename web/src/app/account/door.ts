import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Format } from '../core/format';
import { localHour, hourToNumber } from '../core/zoned';
import { LanguageSwitch } from '../ui/language-switch';
import { Logo } from '../ui/logo';
import { RoadScene } from '../ui/road-scene';

/** The frame of the pages around an account: the form on the left, the road at the present hour on the right. */
@Component({
  selector: 'fl-door',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [LanguageSwitch, Logo, RoadScene, RouterLink],
  template: `
    <div class="side">
      <header>
        <a routerLink="/"><fl-logo />Fleetly</a>
        <fl-language-switch />
      </header>
      <main><ng-content /></main>
    </div>
    <fl-road-scene [hour]="now" [position]="46" />
  `,
  styles: `
    :host {
      display: grid;
      grid-template-columns: minmax(340px, 5fr) 7fr;
      min-height: 100vh;
    }
    .side {
      display: flex;
      flex-direction: column;
      padding: 22px clamp(20px, 4vw, 64px) 48px;
      background: var(--fl-white);
    }
    header {
      display: flex;
      justify-content: space-between;
      align-items: center;
    }
    a {
      display: flex;
      gap: 10px;
      align-items: center;
      color: inherit;
      font: 800 25px/1 var(--fl-display);
      font-stretch: 122%;
      letter-spacing: -0.03em;
      text-decoration: none;
    }
    fl-logo {
      width: 32px;
    }
    main {
      display: grid;
      gap: 22px;
      align-content: center;
      flex: 1;
      width: 100%;
      max-width: 430px;
      padding-top: 40px;
    }
    @media (max-width: 860px) {
      :host {
        grid-template-columns: 1fr;
        grid-template-rows: 1fr 210px;
      }
    }
  `,
})
export class Door {
  protected readonly now = hourToNumber(localHour(new Date(), inject(Format).zone()));
}
