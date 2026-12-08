import { koalaMarkAdaptiveSvgString } from "~/components/KoalaMark";
import { getBoardPrimaryColor } from "~/util/board-theme.server";

/** Browsers may reuse the icons this long, so a new board color shows up within minutes. */
export const ICON_CACHE_CONTROL = "public, max-age=300";

/**
 * Resource route for `/favicon.svg`: the Koala mark with the board's color,
 * rendered on the server so every browser tab, bookmark and search result
 * shows the current board color. The SVG switches to light outlines by itself
 * when the browser is in dark mode.
 */
export async function loader() {
  const primary = await getBoardPrimaryColor();

  return new Response(koalaMarkAdaptiveSvgString(primary), {
    headers: {
      "Content-Type": "image/svg+xml",
      "Cache-Control": ICON_CACHE_CONTROL,
    },
  });
}
