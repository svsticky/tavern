import { getSettingsById } from "~/api";
import { BOARD_THEME_SETTINGS } from "~/util/theme-settings";

/** How long the server keeps a fetched board color before asking the backend again. */
export const BOARD_COLOR_CACHE_MS = 60_000;

/** How long the server waits for the backend before falling back to the default color. */
const FETCH_TIMEOUT_MS = 2_000;

const DEFAULT_PRIMARY =
  BOARD_THEME_SETTINGS.find((s) => s.name === "BoardPrimary")?.fallback ??
  "#fa6b20";

let cached: { color: string; expiresAt: number } | null = null;

/**
 * Checks that a value is a plain hex color such as `#fa6b20`. The color ends up
 * inside SVG markup and the web app manifest, so anything else is rejected.
 */
export const isHexColor = (value: unknown): value is string =>
  typeof value === "string" &&
  /^#(?:[0-9a-f]{3}|[0-9a-f]{4}|[0-9a-f]{6}|[0-9a-f]{8})$/i.test(value);

/**
 * Gets the board's primary color on the server, for the favicon, the app icons
 * and the manifest. Falls back to the default color when the backend can't be
 * reached or returns something that isn't a hex color, so icons always render.
 */
export async function getBoardPrimaryColor(now = Date.now()): Promise<string> {
  if (cached && cached.expiresAt > now) return cached.color;

  let color: string = DEFAULT_PRIMARY;

  try {
    const response = await getSettingsById({
      path: { id: "BoardPrimary" },
      timeout: FETCH_TIMEOUT_MS,
    });

    if (response.error) throw response.error;

    if (!isHexColor(response.data?.value)) {
      throw new Error(
        `The board primary color is not a hex color: ${response.data?.value}`,
      );
    }
    color = response.data.value;
  } catch (error) {
    console.warn("Could not load the board color for the app icons.", error);
  }

  cached = { color, expiresAt: now + BOARD_COLOR_CACHE_MS };
  return color;
}

/** Clears the cached board color. Only intended for tests. */
export function resetBoardColorCache(): void {
  cached = null;
}
