import { afterEach, describe, expect, it, vi } from "vitest";
import { registerServiceWorker } from "~/util/service-worker";

describe("registerServiceWorker", () => {
  afterEach(() => {
    delete (navigator as unknown as Record<string, unknown>).serviceWorker;
  });

  const withServiceWorker = (register: ReturnType<typeof vi.fn>) =>
    Object.defineProperty(navigator, "serviceWorker", {
      configurable: true,
      value: { register },
    });

  it("registers the service worker", async () => {
    const register = vi.fn().mockResolvedValue({});
    withServiceWorker(register);

    await registerServiceWorker();

    expect(register).toHaveBeenCalledWith("/sw.js");
  });

  it("logs instead of failing when the service worker can't register", async () => {
    withServiceWorker(vi.fn().mockRejectedValue(new Error("nope")));
    const warn = vi.spyOn(console, "warn").mockImplementation(() => {});

    await registerServiceWorker();

    expect(warn).toHaveBeenCalled();
    warn.mockRestore();
  });

  it("does nothing without service worker support", async () => {
    await expect(registerServiceWorker()).resolves.toBeUndefined();
  });
});
