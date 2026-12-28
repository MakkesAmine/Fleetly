import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { NavigationEnd, Router, RouterOutlet } from '@angular/router';

/** The page, and the two shades that every drawn car uses. */
@Component({
  selector: 'fl-root',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterOutlet],
  template: `
    <svg width="0" height="0" aria-hidden="true">
      <defs>
        <linearGradient id="fl-shade" x1="0" y1="0" x2="0" y2="1">
          <stop offset="0" stop-color="#fff" stop-opacity=".38" />
          <stop offset=".45" stop-color="#fff" stop-opacity="0" />
          <stop offset=".62" stop-color="#000" stop-opacity="0" />
          <stop offset="1" stop-color="#000" stop-opacity=".34" />
        </linearGradient>
        <linearGradient id="fl-glass" x1="0" y1="0" x2="1" y2="1">
          <stop offset="0" stop-color="#5e8794" />
          <stop offset=".5" stop-color="#23414b" />
          <stop offset="1" stop-color="#15303a" />
        </linearGradient>
      </defs>
    </svg>
    <router-outlet />
  `,
  styles: `
    svg {
      position: absolute;
    }
  `,
})
export class App {
  constructor() {
    // After a change of page, the keyboard and the screen reader start from its title.
    let page = '';
    inject(Router).events.subscribe((event) => {
      if (!(event instanceof NavigationEnd)) return;
      const next = event.urlAfterRedirects.split(/[?#]/)[0];
      if (page && page !== next) {
        setTimeout(() => {
          const title = document.querySelector<HTMLElement>('main h1');
          title?.setAttribute('tabindex', '-1');
          title?.focus({ preventScroll: true });
        });
      }
      page = next;
    });
  }
}
