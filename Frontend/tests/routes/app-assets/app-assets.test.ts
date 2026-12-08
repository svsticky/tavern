import { beforeEach, describe, expect, it, vi } from "vitest";
import { loader as appIconLoader } from "~/routes/app-assets/app-icon";
import { loader as pngIconLoader } from "~/routes/app-assets/app-icon-png";
import {
  loader as faviconLoader,
  ICON_CACHE_CONTROL,
} from "~/routes/app-assets/favicon";
import { loader as manifestLoader } from "~/routes/app-assets/manifest";

vi.mock("~/util/board-theme.server", () => ({
  getBoardPrimaryColor: vi.fn().mockResolvedValue("#123456"),
}));

const request = (path: string) => ({
  request: new Request(`http://localhost${path}`),
});

describe("app asset routes", () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it("serves the favicon as an svg in the board color", async () => {
    const response = await faviconLoader();

    expect(response.headers.get("Content-Type")).toBe("image/svg+xml");
    expect(response.headers.get("Cache-Control")).toBe(ICON_CACHE_CONTROL);
    const svg = await response.text();
    expect(svg).toContain('fill="#123456"');
    expect(svg).toContain("prefers-color-scheme: dark");
  });

  it("serves the app icon and a smaller maskable variant", async () => {
    const icon = await (await appIconLoader(request("/app-icon.svg"))).text();
    const maskable = await (
      await appIconLoader(request("/app-icon-maskable.svg"))
    ).text();

    expect(icon).toContain('fill="#123456"');
    expect(icon).toContain("scale(0.84)");
    expect(maskable).toContain("scale(0.62)");
  });

  it("serves a manifest that makes the app installable in the board color", async () => {
    const response = await manifestLoader();

    expect(response.headers.get("Content-Type")).toBe(
      "application/manifest+json",
    );
    const manifest = await response.json();
    expect(manifest).toMatchObject({
      name: "Koala",
      start_url: "/",
      display: "standalone",
      theme_color: "#123456",
    });
    expect(manifest.icons.map((i: { src: string }) => i.src)).toEqual([
      "/app-icon.svg",
      "/app-icon-192.png",
      "/app-icon-512.png",
      "/app-icon-maskable-512.png",
    ]);
    expect(manifest.icons[3].purpose).toBe("maskable");
  });

  it.each([
    ["/apple-touch-icon.png", 180],
    ["/app-icon-192.png", 192],
    ["/app-icon-512.png", 512],
    ["/app-icon-maskable-512.png", 512],
  ])("serves %s as a %ipx png", async (path, size) => {
    const response = await pngIconLoader(request(path));

    expect(response.headers.get("Content-Type")).toBe("image/png");
    const png = new Uint8Array(await response.arrayBuffer());
    // PNG signature, then the IHDR chunk with width and height (big-endian).
    expect(Array.from(png.slice(1, 4))).toEqual([0x50, 0x4e, 0x47]);
    const view = new DataView(png.buffer);
    expect(view.getUint32(16)).toBe(size);
    expect(view.getUint32(20)).toBe(size);
  });

  it("answers 404 for an unknown png icon", async () => {
    const response = await pngIconLoader(request("/app-icon-1.png"));
    expect(response.status).toBe(404);
  });
});
