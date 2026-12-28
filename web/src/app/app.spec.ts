import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import {
  provideRouter,
  Router,
  withComponentInputBinding,
  withRouterConfig,
} from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { routes } from './app.routes';
import type { MemberRole, SessionDto } from './core/api.types';
import { Live } from './core/live';

const session = (role?: MemberRole): SessionDto =>
  ({
    account: role
      ? { id: 'u1', fullName: 'Meriem A.', email: 'm@example.test', locale: 'fr' }
      : null,
    agencies: role ? [{ slug: 'jasmin', name: 'Jasmin', role }] : [],
  }) as SessionDto;

async function goTo(url: string, who: SessionDto, refusals = 0): Promise<string> {
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(),
      provideHttpClientTesting(),
      provideRouter(
        routes,
        withComponentInputBinding(),
        withRouterConfig({ paramsInheritanceStrategy: 'always' }),
      ),
    ],
  });
  const harness = await RouterTestingHarness.create();
  const arrived = harness.navigateByUrl(url);
  const http = TestBed.inject(HttpTestingController);
  while (refusals--) {
    await vi.waitFor(() =>
      http.expectOne('/api/session').flush('', { status: 429, statusText: 'Too many requests' }),
    );
  }
  await vi.waitFor(() => http.expectOne('/api/session').flush(who), 3000);
  await arrived;
  return TestBed.inject(Router).url;
}

describe('App routes', () => {
  beforeEach(() => {
    localStorage.setItem('fleetly.lang', 'fr');
    vi.spyOn(Live.prototype, 'watch').mockResolvedValue(); // no server here
  });

  it('asks a visitor to sign in before the office, and remembers where they were going', async () => {
    expect(await goTo('/office/jasmin/calendar', session())).toBe(
      '/sign-in?next=%2Foffice%2Fjasmin%2Fcalendar',
    );
  });

  it('signs nobody out when the server is too busy to answer', async () => {
    const arrived = goTo('/office/jasmin/calendar', session('Admin'), 1);
    expect(await arrived).toBe('/office/jasmin/calendar');
  });

  it('hides the office of another agency', async () => {
    expect(await goTo('/office/corail/calendar', session('Admin'))).toBe('/nowhere');
  });

  it('brings an employee who opens the settings back to the day', async () => {
    expect(await goTo('/office/jasmin/settings', session('Employee'))).toBe('/office/jasmin/today');
  });

  it('lets an administrator open the settings', async () => {
    expect(await goTo('/office/jasmin/settings', session('Admin'))).toBe('/office/jasmin/settings');
  });
});
