import { APP_ICON_BACKGROUND } from "~/util/app-icon";
import { getBoardPrimaryColor } from "~/util/board-theme.server";
import { ICON_CACHE_CONTROL } from "./favicon";

/**
 * Resource route for `/manifest.webmanifest`, which makes Koala installable as
 * an app ("Add to Home Screen"). Rendered on the server so the app's title bar
 * follows the board's color.
 */
export async function loader() {
  const primary = await getBoardPrimaryColor();

  const manifest = {
    name: "Koala",
    short_name: "Koala",
    start_url: "/",
    scope: "/",
    display: "standalone",
    theme_color: primary,
    background_color: APP_ICON_BACKGROUND,
    icons: [
      {
        src: "/app-icon.svg",
        sizes: "any",
        type: "image/svg+xml",
        purpose: "any",
      },
      {
        src: "/app-icon-192.png",
        sizes: "192x192",
        type: "image/png",
        purpose: "any",
      },
      {
        src: "/app-icon-512.png",
        sizes: "512x512",
        type: "image/png",
        purpose: "any",
      },
      {
        src: "/app-icon-maskable-512.png",
        sizes: "512x512",
        type: "image/png",
        purpose: "maskable",
      },
    ],
  };

  return new Response(JSON.stringify(manifest), {
    headers: {
      "Content-Type": "application/manifest+json",
      "Cache-Control": ICON_CACHE_CONTROL,
    },
  });
}
