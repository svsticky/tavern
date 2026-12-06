import type { AxiosError, AxiosInstance } from "axios";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import {
  LOGIN_REDIRECT_KEY,
  LOGIN_REDIRECT_LOOP_MS,
  recoverFromUnauthorized,
} from "~/auth/unauthorized";
import { createMockAuthService } from "~/testUtils";

const unauthorized = (
  config: Record<string, unknown> | undefined = { headers: {} },
) => ({ response: { status: 401 }, config }) as unknown as AxiosError;

const NOW = 1_000_000;

describe("recoverFromUnauthorized", () => {
  const originalLocation = window.location;
  let instance: AxiosInstance;

  beforeEach(() => {
    sessionStorage.clear();
    vi.spyOn(console, "warn").mockImplementation(() => {});
    instance = {
      request: vi.fn(async () => ({ status: 200 })),
    } as unknown as AxiosInstance;
    // @ts-expect-error - replacing window.location with a stub for the assertions
    delete window.location;
    // @ts-expect-error - partial stub is enough here
    window.location = { href: "https://koala.test/activities" };
  });

  afterEach(() => {
    // @ts-expect-error - restoring the real Location object
    window.location = originalLocation;
    vi.restoreAllMocks();
  });

  it("retries the request once with a refreshed token", async () => {
    const authService = createMockAuthService({
      getToken: vi.fn(async () => "fresh"),
    });
    const error = unauthorized();

    await expect(
      recoverFromUnauthorized(error, instance, authService, NOW),
    ).resolves.toEqual({
      status: 200,
    });

    expect(instance.request).toHaveBeenCalledWith(
      expect.objectContaining({
        _authRetried: true,
        headers: { Authorization: "Bearer fresh" },
      }),
    );
    expect(authService.login).not.toHaveBeenCalled();
    expect(authService.logout).not.toHaveBeenCalled();
  });

  it("signs in again, back to the same page, instead of logging out", async () => {
    const authService = createMockAuthService({
      getToken: vi.fn(async () => null),
    });
    const error = unauthorized();

    await expect(
      recoverFromUnauthorized(error, instance, authService, NOW),
    ).rejects.toBe(error);

    expect(authService.login).toHaveBeenCalledWith(
      "https://koala.test/activities",
    );
    expect(authService.logout).not.toHaveBeenCalled();
    expect(sessionStorage.getItem(LOGIN_REDIRECT_KEY)).toBe(String(NOW));
  });

  it("signs in again when the retried request is unauthorized too", async () => {
    const authService = createMockAuthService();
    const error = unauthorized({ headers: {}, _authRetried: true });

    await expect(
      recoverFromUnauthorized(error, instance, authService, NOW),
    ).rejects.toBe(error);

    expect(instance.request).not.toHaveBeenCalled();
    expect(authService.login).toHaveBeenCalled();
  });

  it("logs out when signing in again didn't help within the loop window", async () => {
    sessionStorage.setItem(
      LOGIN_REDIRECT_KEY,
      String(NOW - LOGIN_REDIRECT_LOOP_MS + 1),
    );
    const authService = createMockAuthService({
      getToken: vi.fn(async () => null),
    });

    await recoverFromUnauthorized(
      unauthorized(),
      instance,
      authService,
      NOW,
    ).catch(() => {});

    expect(window.location.href).toBe("/logout");
    expect(authService.login).not.toHaveBeenCalled();
    expect(sessionStorage.getItem(LOGIN_REDIRECT_KEY)).toBeNull();
  });

  it("signs in again when the previous redirect is older than the loop window", async () => {
    sessionStorage.setItem(
      LOGIN_REDIRECT_KEY,
      String(NOW - LOGIN_REDIRECT_LOOP_MS),
    );
    const authService = createMockAuthService({
      getToken: vi.fn(async () => null),
    });

    await recoverFromUnauthorized(
      unauthorized(),
      instance,
      authService,
      NOW,
    ).catch(() => {});

    expect(authService.login).toHaveBeenCalled();
  });

  it("falls back to /logout when there is no ready auth service", async () => {
    await recoverFromUnauthorized(unauthorized(), instance, null, NOW).catch(
      () => {},
    );
    expect(window.location.href).toBe("/logout");

    const notReady = createMockAuthService({ isReady: () => false });
    window.location.href = "";
    await recoverFromUnauthorized(
      unauthorized(undefined),
      instance,
      notReady,
      NOW,
    ).catch(() => {});
    expect(window.location.href).toBe("/logout");
    expect(notReady.getToken).not.toHaveBeenCalled();
  });
});
