import { PNG_APP_ICONS, renderAppIconPng } from "~/util/app-icon-png.server";
import { getBoardPrimaryColor } from "~/util/board-theme.server";
import { ICON_CACHE_CONTROL } from "./favicon";

/**
 * Resource route for the PNG app icons (`/apple-touch-icon.png`,
 * `/app-icon-192.png`, ...): the same icon as `/app-icon.svg`, for iOS and
 * Android home screens that don't accept SVG.
 */
export async function loader({ request }: { request: Request }) {
  const icon = PNG_APP_ICONS[new URL(request.url).pathname];
  if (!icon) return new Response("Not found", { status: 404 });

  const primary = await getBoardPrimaryColor();
  const png = renderAppIconPng(primary, icon.size, icon.maskable);

  return new Response(new Uint8Array(png), {
    headers: {
      "Content-Type": "image/png",
      "Cache-Control": ICON_CACHE_CONTROL,
    },
  });
}
