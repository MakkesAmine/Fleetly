import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { ApplicationConfig, provideBrowserGlobalErrorListeners } from '@angular/core';
import {
  ActivatedRouteSnapshot,
  provideRouter,
  withComponentInputBinding,
  withInMemoryScrolling,
  withRouterConfig,
  withViewTransitions,
} from '@angular/router';
import { routes } from './app.routes';
import { expired } from './core/expired';

const address = (route: ActivatedRouteSnapshot): string =>
  route.url.join('/') + (route.firstChild ? `/${address(route.firstChild)}` : '');

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    // The anti-forgery cookie of the API is copied into its header by Angular: same names on both sides.
    provideHttpClient(withInterceptors([expired])),
    provideRouter(
      routes,
      withComponentInputBinding(),
      withRouterConfig({ paramsInheritanceStrategy: 'always' }),
      withInMemoryScrolling({ scrollPositionRestoration: 'enabled', anchorScrolling: 'enabled' }),
      withViewTransitions({
        skipInitialTransition: true,
        // Only a change of page: moving a date changes the address too, and nothing should blink
        onViewTransitionCreated: ({ transition, from, to }) => {
          if (address(from) === address(to)) transition.skipTransition();
        },
      }),
    ),
  ],
};
