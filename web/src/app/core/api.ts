import { HttpClient, HttpErrorResponse, HttpResourceRef } from '@angular/common/http';
import { inject, Injectable, linkedSignal, Signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';

/** A refusal of the server. The code is stable, the interface chooses the words (see errors.ts). */
export class ApiError extends Error {
  constructor(
    readonly status: number,
    readonly code: string,
    readonly details: Record<string, unknown> = {},
  ) {
    super(code);
  }
}

export function toApiError(error: unknown): ApiError {
  if (error instanceof ApiError) return error;
  if (!(error instanceof HttpErrorResponse)) throw error;
  if (error.status === 0) return new ApiError(0, 'OFFLINE');
  const body = (typeof error.error === 'object' && error.error) || {};
  return new ApiError(
    error.status,
    body.code ?? (body.errors ? 'BAD_REQUEST' : 'UNEXPECTED'),
    body,
  );
}

/** Everything that changes something. Pages read with httpResource; get() is for the answer to one click. */
@Injectable({ providedIn: 'root' })
export class Api {
  private readonly http = inject(HttpClient);

  readonly get = <T>(url: string) => this.send<T>('GET', url);
  readonly post = <T = void>(url: string, body: unknown = null, headers = {}) =>
    this.send<T>('POST', url, body, headers);
  readonly put = <T = void>(url: string, body: unknown) => this.send<T>('PUT', url, body);
  readonly delete = <T = void>(url: string) => this.send<T>('DELETE', url);

  private async send<T>(method: string, url: string, body?: unknown, headers = {}): Promise<T> {
    try {
      return await firstValueFrom(this.http.request<T>(method, url, { body, headers }));
    } catch (error) {
      throw toApiError(error);
    }
  }
}

/** The last value received stays on screen while the next one is on its way. */
export function kept<T>(resource: HttpResourceRef<T | undefined>): Signal<T | undefined> {
  return linkedSignal<T | undefined, T | undefined>({
    source: () => (resource.hasValue() ? resource.value() : undefined),
    computation: (value, previous) => value ?? previous?.value,
  }).asReadonly();
}
