import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { MatDialogClose, MatDialogTitle } from '@angular/material/dialog';
import type { VehicleBody } from '../core/api.types';
import { I18n } from '../core/i18n';
import { CarPhoto } from './car-photo';
import { Icon } from './icon';
import { Plate } from './plate';

/** What identifies a car at the top of a panel. Two cars can be the same model: the plate tells them apart. */
export interface CarBrief {
  name: string;
  plate: string;
  body: VehicleBody;
  paint: string;
  photoKey: string | null;
}

export const carOf = (of: {
  vehicleName: string;
  plate: string;
  body: VehicleBody;
  paint: string;
  photoKey: string | null;
}): CarBrief => ({
  name: of.vehicleName,
  plate: of.plate,
  body: of.body,
  paint: of.paint,
  photoKey: of.photoKey,
});

/** The frame of every panel and pop-out: what it is about, a way out, and the buttons always in sight. */
@Component({
  selector: 'fl-panel-frame',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CarPhoto, Icon, MatDialogClose, MatDialogTitle, Plate],
  template: `
    <header>
      @if (car(); as c) {
        <fl-car-photo [photo]="c.photoKey" [body]="c.body" [paint]="c.paint" sizes="104px" />
      }
      <div>
        <h2 mat-dialog-title>{{ heading() }}</h2>
        @if (car(); as c) {
          <p>{{ c.name }} <fl-plate [plate]="c.plate" /></p>
        } @else if (note()) {
          <p>{{ note() }}</p>
        }
      </div>
      <button type="button" mat-dialog-close [attr.aria-label]="t('Fermer', 'Close')">
        <fl-icon name="close" />
      </button>
    </header>
    <div class="body"><ng-content /></div>
    <footer><ng-content select="[foot]" /></footer>
  `,
  styles: `
    :host {
      display: grid;
      grid-template-rows: auto minmax(0, 1fr) auto;
      grid-template-columns: minmax(0, 1fr);
      height: 100%;
    }
    header {
      display: flex;
      gap: 16px;
      align-items: center;
      padding: 20px 20px 18px 24px;
      background:
        radial-gradient(130% 190% at 100% 0, rgb(53 180 242 / 0.3), transparent 60%),
        radial-gradient(90% 160% at 0 100%, rgb(255 185 150 / 0.26), transparent 60%),
        var(--fl-limewash);
    }
    header div {
      flex: 1;
      min-width: 0;
    }
    fl-car-photo {
      width: 104px;
      border-radius: 12px;
      box-shadow: 0 0 0 2px var(--fl-white);
    }
    h2 {
      margin: 0;
      padding: 0;
      font-size: 23px;
      line-height: 1.12;
    }
    h2::before {
      display: none;
    }
    p {
      margin-top: 4px;
      color: #41545c;
      font-size: 15px;
    }
    button {
      display: grid;
      flex: none;
      place-items: center;
      align-self: flex-start;
      width: 40px;
      height: 40px;
      padding: 0;
      border: 0;
      border-radius: 50%;
      background: rgb(255 255 255 / 0.75);
      color: inherit;
      cursor: pointer;
      transition:
        background 0.2s,
        rotate 0.3s var(--fl-soft);
    }
    button:hover {
      background: var(--fl-white);
      rotate: 90deg;
    }
    .body {
      display: flex;
      flex-direction: column;
      gap: 18px;
      padding: 22px 24px 26px;
      overflow-y: auto;
      overscroll-behavior: contain;
    }
    footer {
      display: flex;
      flex-wrap: wrap;
      gap: 10px;
      align-items: center;
      padding: 14px 24px;
      border-top: 1px solid var(--fl-line);
      background: var(--fl-white);
    }
    footer:empty {
      display: none;
    }
    @media (max-width: 620px) {
      header,
      .body,
      footer {
        padding-inline: 18px;
      }
      fl-car-photo {
        width: 84px;
      }
      h2 {
        font-size: 18.5px;
        overflow-wrap: anywhere;
      }
    }
  `,
})
export class PanelFrame {
  protected readonly t = inject(I18n).t;
  readonly heading = input.required<string>();
  readonly note = input('');
  readonly car = input<CarBrief | null>();
}
