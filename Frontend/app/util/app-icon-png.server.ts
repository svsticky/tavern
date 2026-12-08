import { Resvg } from "@resvg/resvg-js";
import { appIconSvg } from "~/util/app-icon";

/** The PNG app icons, by path: iOS only accepts PNG for its home screen icon. */
export const PNG_APP_ICONS: Record<
  string,
  { size: number; maskable: boolean }
> = {
  "/apple-touch-icon.png": { size: 180, maskable: false },
  "/app-icon-192.png": { size: 192, maskable: false },
  "/app-icon-512.png": { size: 512, maskable: false },
  "/app-icon-maskable-512.png": { size: 512, maskable: true },
};

const cache = new Map<string, Buffer>();

/**
 * Renders the app icon as a PNG of the given size. Rendering takes a few
 * milliseconds, so the result is kept per color, size and variant.
 */
export function renderAppIconPng(
  primary: string,
  size: number,
  maskable: boolean,
): Buffer {
  const key = `${primary}|${size}|${maskable}`;
  const cached = cache.get(key);
  if (cached) return cached;

  const png = new Resvg(appIconSvg(primary, maskable), {
    fitTo: { mode: "width", value: size },
  })
    .render()
    .asPng();

  cache.set(key, png);
  return png;
}
