import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { Session } from '../core/session';

/** Where to go once signed in: the page asked for, else the office of the agency, else the home page. */
export function goNext(): (wanted?: string) => Promise<boolean> {
  const [router, session] = [inject(Router), inject(Session)];
  return (wanted) => {
    // Only a page of this application: "//other.site" would leave it.
    if (wanted && /^\/(?![/\\])/.test(wanted)) return router.navigateByUrl(wanted);
    const [agency] = session.agencies();
    return router.navigate(agency ? ['/office', agency.slug, 'today'] : ['/']);
  };
}
