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
    const response = await faviconLoader(request("/favicon.svg"));

    expect(response.headers.get("Content-Type")).toBe("image/svg+xml");
    expect(response.headers.get("Cache-Control")).toBe(ICON_CACHE_CONTROL);
    const svg = await response.text();
    expect(svg).toContain('fill="#123456"');
    expect(svg).toContain("prefers-color-scheme: dark");
  });

  it("forces the light or dark favicon with the theme parameter", async () => {
    const favicon = async (path: string) =>
      (await faviconLoader(request(path))).text();

    const light = await favicon("/favicon.svg?theme=light");
    const dark = await favicon("/favicon.svg?theme=dark");

    for (const svg of [light, dark]) {
      expect(svg).toContain('fill="#123456"');
      expect(svg).not.toContain("prefers-color-scheme");
    }
    expect(light).toContain('fill="#383735"');
    expect(dark).not.toContain('fill="#383735"');
  });

  it("ignores an unknown theme parameter", async () => {
    const svg = await (
      await faviconLoader(request("/favicon.svg?theme=purple"))
    ).text();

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

  it("describes the app in the visitor's language", async () => {
    const description = async (acceptLanguage?: string) => {
      const headers = acceptLanguage
        ? { "Accept-Language": acceptLanguage }
        : undefined;
      const response = await manifestLoader({
        request: new Request("http://localhost/manifest.webmanifest", {
          headers,
        }),
      });
      expect(response.headers.get("Vary")).toBe("Accept-Language");
      const manifest = await response.json();
      return [manifest.lang, manifest.description];
    };

    const [nlLang, nl] = await description("nl-NL,nl;q=0.9,en;q=0.8");
    const [enLang, en] = await description("en-US");
    const [defaultLang] = await description();

    expect([nlLang, enLang, defaultLang]).toEqual(["nl", "en", "en"]);
    expect(nl).not.toBe(en);
  });

  it("serves a manifest that makes the app installable in the board color", async () => {
    const response = await manifestLoader(request("/manifest.webmanifest"));

    expect(response.headers.get("Content-Type")).toBe(
      "application/manifest+json",
    );
    const manifest = await response.json();
    expect(manifest).toMatchObject({
      id: "/",
      name: "Koala",
      start_url: "/",
      display: "standalone",
      orientation: "portrait",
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
