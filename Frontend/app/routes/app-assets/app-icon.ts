import { appIconSvg } from "~/util/app-icon";
import { getBoardPrimaryColor } from "~/util/board-theme.server";
import { ICON_CACHE_CONTROL } from "./favicon";

/**
 * Resource route for `/app-icon.svg` and `/app-icon-maskable.svg`: the icon of
 * the installed app, in the board's color.
 */
export async function loader({ request }: { request: Request }) {
  const maskable = new URL(request.url).pathname.includes("maskable");
  const primary = await getBoardPrimaryColor();

  return new Response(appIconSvg(primary, maskable), {
    headers: {
      "Content-Type": "image/svg+xml",
      "Cache-Control": ICON_CACHE_CONTROL,
    },
  });
}
