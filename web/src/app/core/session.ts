import { httpResource } from '@angular/common/http';
import { computed, inject, Injectable } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { Api, kept } from './api';
import type { NewAgencyRequest, ProfileRequest, RegisterRequest, SessionDto } from './api.types';
import { I18n } from './i18n';

/** Who is signed in, and the agencies where this person works. The cookie itself is out of reach of the page. */
@Injectable({ providedIn: 'root' })
export class Session {
  private readonly api = inject(Api);
  private readonly i18n = inject(I18n);
  private readonly current = httpResource<SessionDto>(() => '/api/session');

  // A request that fails says nothing about who is there: the last answer stays.
  private readonly last = kept(this.current);
  readonly account = computed(() => this.last()?.account ?? null);
  readonly agencies = computed(() => this.last()?.agencies ?? []);
  readonly memberOf = (slug: string) => this.agencies().find((agency) => agency.slug === slug);

  /** Resolves when the server has said who is there, or false when it does not answer after three tries. */
  async known(): Promise<boolean> {
    for (let failures = 0; !this.last();) {
      await pause(15);
      if (this.current.isLoading() || !this.current.error()) continue;
      if (++failures === 3) return false;
      await pause(700 * failures);
      this.current.reload();
    }
    return true;
  }

  signIn = (email: string, password: string) =>
    this.enter(this.api.post<SessionDto>('/api/session', { email, password }));
  register = (request: Omit<RegisterRequest, 'locale'>) =>
    this.enter(
      this.api.post<SessionDto>('/api/accounts', { ...request, locale: this.i18n.lang() }),
    );
  /** The code of six digits sent by e-mail proves that the address belongs to this person. */
  confirm = (code: string) =>
    this.enter(this.api.post<SessionDto>('/api/accounts/me/confirmation', { code }));
  sendCode = () => this.api.post('/api/accounts/me/confirmation/code');
  forgot = (email: string) => this.api.post('/api/password-resets', { email });
  resetPassword = (token: string, password: string) =>
    this.api.post(`/api/password-resets/${encodeURIComponent(token)}`, { password });
  openAgency = (request: NewAgencyRequest) =>
    this.enter(this.api.post<SessionDto>('/api/agencies', request));
  signOut = () => this.enter(this.api.delete<SessionDto>('/api/session'));
  accept = (token: string) =>
    this.enter(this.api.post<SessionDto>(`/api/invitations/${encodeURIComponent(token)}`));
  saveProfile = (profile: Omit<ProfileRequest, 'locale'>) =>
    this.enter(
      this.api.put<SessionDto>('/api/accounts/me', { ...profile, locale: this.i18n.lang() }),
    );
  /** The version changes with the photo: the browser keeps the old one no longer than needed. */
  readonly photo = computed(() => {
    const version = this.account()?.photoVersion;
    return version ? `/api/accounts/me/photo?v=${version}` : null;
  });
  savePhoto = (photo: Blob) => {
    const form = new FormData();
    form.append('file', photo, 'photo');
    return this.enter(this.api.put<SessionDto>('/api/accounts/me/photo', form));
  };
  removePhoto = () => this.enter(this.api.delete<SessionDto>('/api/accounts/me/photo'));
  changePassword = (current: string, next: string) =>
    this.enter(this.api.post<SessionDto>('/api/accounts/me/password', { current, next }));
  deleteAccount = (password: string) =>
    this.enter(this.api.post<SessionDto>('/api/accounts/me/deletion', { password }));

  /** The page keeps a copy of the session: after a 401 it is asked again. */
  refresh = () => this.current.reload();

  private async enter(answer: Promise<SessionDto>): Promise<SessionDto> {
    const session = await answer;
    this.current.set(session);
    return session;
  }
}

const pause = (ms: number) => new Promise((resolve) => setTimeout(resolve, ms));

const toPage = (path: string, url: string) =>
  inject(Router).createUrlTree([path], { queryParams: { next: url } });

/** Comfort only: the server checks every request again. */
export const signedInGuard: CanActivateFn = async (_, state) => {
  const session = inject(Session);
  const [signIn, wait] = [toPage('/sign-in', state.url), toPage('/unavailable', state.url)];
  if (!(await session.known())) return wait;
  return session.account() ? true : signIn;
};

export const staffGuard: CanActivateFn = async (route, state) => {
  const session = inject(Session);
  const [signIn, wait] = [toPage('/sign-in', state.url), toPage('/unavailable', state.url)];
  const nowhere = inject(Router).createUrlTree(['/nowhere']);
  if (!(await session.known())) return wait;
  if (!session.account()) return signIn;
  return session.memberOf(route.params['agency']) ? true : nowhere;
};

export const adminGuard: CanActivateFn = (route) => {
  const slug = route.params['agency'];
  return inject(Session).memberOf(slug)?.role === 'Admin'
    ? true
    : inject(Router).createUrlTree(['/office', slug, 'today']);
};
