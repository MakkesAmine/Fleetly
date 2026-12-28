import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject, Injector } from '@angular/core';
import { Router } from '@angular/router';
import { tap } from 'rxjs';
import { Session } from './session';

/** The session ended while the page was open: sign in again, then come back to the same page. */
export const expired: HttpInterceptorFn = (request, next) => {
  const injector = inject(Injector);
  return next(request).pipe(
    tap({
      error: (error) => {
        // A wrong password is a 401 too: the form explains it, and the session is still there.
        if (
          !(error instanceof HttpErrorResponse) ||
          error.status !== 401 ||
          error.error?.code === 'WRONG_CREDENTIALS'
        )
          return;
        const router = injector.get(Router);
        injector.get(Session).refresh();
        void router.navigate(['/sign-in'], { queryParams: { next: router.url } });
      },
    }),
  );
};
