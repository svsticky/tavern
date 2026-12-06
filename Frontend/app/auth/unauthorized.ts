import type { AxiosError, AxiosInstance, AxiosResponse } from "axios";
import type { IAuthService } from "./IAuthService";

/** Marks a request that was already retried once with a refreshed token. */
type RetriableConfig = NonNullable<AxiosError["config"]> & {
  _authRetried?: boolean;
};

/** When the last 401-triggered login redirect happened, to detect a redirect loop. */
export const LOGIN_REDIRECT_KEY = "koala-unauthorized-login-redirect";
/** A second 401 redirect within this window means logging in again doesn't help. */
export const LOGIN_REDIRECT_LOOP_MS = 60_000;

const recentlyRedirected = (now: number) => {
  const last = Number(sessionStorage.getItem(LOGIN_REDIRECT_KEY));
  return (
    Number.isFinite(last) && last > 0 && now - last < LOGIN_REDIRECT_LOOP_MS
  );
};

/**
 * Handles a 401 from the API without ending the member's Keycloak session.
 *
 * 1. Refreshes the access token and retries the request once: the usual cause is a
 *    token that expired just before the request went out.
 * 2. If that doesn't help, sends the member through Keycloak's login, back to the same
 *    page. While their Keycloak session (e.g. "Remember me") is still valid, Keycloak
 *    signs them straight back in without a password.
 * 3. Only if that already happened within the last minute, so logging in again doesn't
 *    fix it, falls back to `/logout`, which ends the session, to avoid a redirect loop.
 *
 * @returns The retried request's response; otherwise rejects with the original error.
 */
export async function recoverFromUnauthorized(
  error: AxiosError,
  instance: AxiosInstance,
  authService: IAuthService | null,
  now = Date.now(),
): Promise<AxiosResponse> {
  const config = error.config as RetriableConfig | undefined;

  if (authService?.isReady() && config && !config._authRetried) {
    const token = await authService.getToken();
    if (token) {
      config._authRetried = true;
      config.headers.Authorization = `Bearer ${token}`;
      return instance.request(config);
    }
  }

  if (!authService?.isReady() || recentlyRedirected(now)) {
    console.warn("Unauthorized, logging out...");
    sessionStorage.removeItem(LOGIN_REDIRECT_KEY);
    window.location.href = "/logout";
  } else {
    console.warn("Unauthorized, signing in again...");
    sessionStorage.setItem(LOGIN_REDIRECT_KEY, String(now));
    await authService.login(window.location.href);
  }

  return Promise.reject(error);
}
