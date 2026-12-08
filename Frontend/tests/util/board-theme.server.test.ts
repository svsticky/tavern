import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import {
  BOARD_COLOR_CACHE_MS,
  getBoardPrimaryColor,
  isHexColor,
  resetBoardColorCache,
} from "~/util/board-theme.server";

const respondWith = (body: unknown, ok = true) =>
  vi.fn().mockResolvedValue({ ok, json: async () => body });

describe("isHexColor", () => {
  it.each(["#abc", "#abcd", "#aabbcc", "#AABBCCDD"])("accepts %s", (c) => {
    expect(isHexColor(c)).toBe(true);
  });

  it.each([
    "red",
    "#ab",
    "#gggggg",
    'abc"/><script>',
    "#fff;}",
    undefined,
    42,
  ])("rejects %s", (c) => {
    expect(isHexColor(c)).toBe(false);
  });
});

describe("getBoardPrimaryColor", () => {
  let warnSpy: ReturnType<typeof vi.spyOn>;

  beforeEach(() => {
    resetBoardColorCache();
    warnSpy = vi.spyOn(console, "warn").mockImplementation(() => {});
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    warnSpy.mockRestore();
  });

  it("returns the board color from the backend", async () => {
    const fetchMock = respondWith({ name: "BoardPrimary", value: "#123456" });
    vi.stubGlobal("fetch", fetchMock);

    await expect(getBoardPrimaryColor()).resolves.toBe("#123456");
    expect(fetchMock.mock.calls[0][0]).toMatch(/\/settings\/BoardPrimary$/);
  });

  it("falls back to the default color for a value that isn't a hex color", async () => {
    vi.stubGlobal("fetch", respondWith({ value: 'red"/><script>' }));

    await expect(getBoardPrimaryColor()).resolves.toBe("#fa6b20");
  });

  it("falls back to the default color when the backend returns an error", async () => {
    vi.stubGlobal("fetch", respondWith({}, false));

    await expect(getBoardPrimaryColor()).resolves.toBe("#fa6b20");
  });

  it("falls back to the default color when the backend can't be reached", async () => {
    vi.stubGlobal("fetch", vi.fn().mockRejectedValue(new Error("down")));

    await expect(getBoardPrimaryColor()).resolves.toBe("#fa6b20");
    expect(warnSpy).toHaveBeenCalled();
  });

  it("caches the color and asks the backend again once the cache expires", async () => {
    const fetchMock = respondWith({ value: "#123456" });
    vi.stubGlobal("fetch", fetchMock);

    await getBoardPrimaryColor(0);
    await getBoardPrimaryColor(BOARD_COLOR_CACHE_MS - 1);
    expect(fetchMock).toHaveBeenCalledTimes(1);

    await getBoardPrimaryColor(BOARD_COLOR_CACHE_MS);
    expect(fetchMock).toHaveBeenCalledTimes(2);
  });
});
