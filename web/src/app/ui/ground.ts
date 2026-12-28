import { ChangeDetectionStrategy, Component } from '@angular/core';

/** Behind the panes of glass: the sky of the day and the light of the evening, drifting very slowly. */
@Component({
  selector: 'fl-ground',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { 'aria-hidden': 'true' },
  template: `<i></i><i class="warm"></i><i class="deep"></i>`,
  styles: `
    :host {
      position: fixed;
      z-index: -1;
      inset: 0;
      overflow: hidden;
      background: var(--fl-limewash);
      pointer-events: none;
    }
    i {
      position: absolute;
      top: -34vmax;
      right: -18vmax;
      width: 82vmax;
      height: 82vmax;
      border-radius: 50%;
      background: radial-gradient(closest-side, rgb(53 180 242 / 0.3), transparent);
      animation: drift 46s ease-in-out infinite alternate;
    }
    .warm {
      top: auto;
      right: auto;
      bottom: -40vmax;
      left: 4vmax;
      background: radial-gradient(closest-side, rgb(255 185 150 / 0.36), transparent);
      animation-duration: 58s;
      animation-direction: alternate-reverse;
    }
    .deep {
      top: 26vmax;
      right: 12vmax;
      width: 54vmax;
      height: 54vmax;
      background: radial-gradient(closest-side, rgb(23 85 99 / 0.13), transparent);
      animation-duration: 71s;
    }
    @keyframes drift {
      from {
        transform: translate(-5vmax, -2vmax) scale(0.94);
      }
      to {
        transform: translate(7vmax, 6vmax) scale(1.1);
      }
    }
  `,
})
export class Ground {}
