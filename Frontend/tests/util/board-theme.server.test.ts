import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import {
  BOARD_COLOR_CACHE_MS,
  getBoardPrimaryColor,
  isHexColor,
  resetBoardColorCache,
} from "~/util/board-theme.server";

const { getSettingsById } = vi.hoisted(() => ({
  getSettingsById: vi.fn(),
}));

vi.mock("~/api", () => ({ getSettingsById }));

const respondWith = (data: unknown) =>
  getSettingsById.mockResolvedValue({ data, error: undefined });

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
    getSettingsById.mockReset();
    warnSpy = vi.spyOn(console, "warn").mockImplementation(() => {});
  });

  afterEach(() => {
    warnSpy.mockRestore();
  });

  it("returns the board color from the backend", async () => {
    respondWith({ name: "BoardPrimary", value: "#123456" });

    await expect(getBoardPrimaryColor()).resolves.toBe("#123456");
    expect(getSettingsById).toHaveBeenCalledWith(
      expect.objectContaining({ path: { id: "BoardPrimary" } }),
    );
  });

  it("asks the backend with a timeout, so the icons never hang on a slow backend", async () => {
    respondWith({ value: "#123456" });

    await getBoardPrimaryColor();

    expect(getSettingsById).toHaveBeenCalledWith(
      expect.objectContaining({ timeout: expect.any(Number) }),
    );
  });

  it("falls back to the default color for a value that isn't a hex color", async () => {
    respondWith({ value: 'red"/><script>' });

    await expect(getBoardPrimaryColor()).resolves.toBe("#fa6b20");
  });

  it("falls back to the default color when the backend returns an error", async () => {
    getSettingsById.mockResolvedValue({ data: undefined, error: {} });

    await expect(getBoardPrimaryColor()).resolves.toBe("#fa6b20");
    expect(warnSpy).toHaveBeenCalled();
  });

  it("falls back to the default color when the backend can't be reached", async () => {
    getSettingsById.mockRejectedValue(new Error("down"));

    await expect(getBoardPrimaryColor()).resolves.toBe("#fa6b20");
    expect(warnSpy).toHaveBeenCalled();
  });

  it("caches the color and asks the backend again once the cache expires", async () => {
    respondWith({ value: "#123456" });

    await getBoardPrimaryColor(0);
    await getBoardPrimaryColor(BOARD_COLOR_CACHE_MS - 1);
    expect(getSettingsById).toHaveBeenCalledTimes(1);

    await getBoardPrimaryColor(BOARD_COLOR_CACHE_MS);
    expect(getSettingsById).toHaveBeenCalledTimes(2);
  });
});
