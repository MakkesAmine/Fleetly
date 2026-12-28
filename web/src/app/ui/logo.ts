import { booleanAttribute, ChangeDetectionStrategy, Component, input } from '@angular/core';

/** An F made of the "now" line and two bookings that never touch. The dot is the car. */
@Component({
  selector: 'fl-logo',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <svg
      viewBox="0 0 64 64"
      [class.animated]="animated()"
      [attr.role]="label() ? 'img' : null"
      [attr.aria-label]="label() || null"
      [attr.aria-hidden]="label() ? null : true"
    >
      <g transform="translate(6.5 0) skewX(-8)">
        <rect class="now" x="6" y="6" width="9" height="52" rx="4.5" />
        <rect class="booking" x="19" y="6" width="37" height="14" rx="7" />
        <rect class="booking next" x="19" y="26" width="19" height="14" rx="7" />
        <circle class="car" cx="49" cy="33" r="7" />
      </g>
    </svg>
  `,
  styles: `
    :host {
      display: inline-block;
      flex: none;
      line-height: 0;
    }
    svg {
      width: 100%;
      fill: currentcolor;
      overflow: visible;
    }
    .car {
      fill: var(--fl-logo-car);
    }
    .now {
      transform-box: fill-box;
      transform-origin: 50% 0;
    }
    .booking {
      transform-box: fill-box;
      transform-origin: 0 50%;
    }
    .animated .now {
      animation: grow-down 0.4s var(--fl-soft) both;
    }
    .animated .booking {
      animation: grow-right 0.6s 0.32s var(--fl-glide) both;
    }
    .animated .next {
      animation-duration: 0.5s;
      animation-delay: 0.56s;
    }
    .animated .car {
      animation: roll-in 0.8s 0.78s var(--fl-soft) both;
    }
    @keyframes grow-down {
      from {
        transform: scaleY(0);
      }
    }
    @keyframes grow-right {
      from {
        transform: scaleX(0);
        opacity: 0;
      }
    }
    @keyframes roll-in {
      from {
        transform: translateX(-26px);
        opacity: 0;
      }
      30% {
        opacity: 1;
      }
    }
  `,
})
export class Logo {
  /** Name read by screen readers. Leave empty when "Fleetly" is written next to the logo. */
  readonly label = input('');
  readonly animated = input(false, { transform: booleanAttribute });
}
