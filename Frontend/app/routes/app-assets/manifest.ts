import { APP_ICON_BACKGROUND } from "~/util/app-icon";
import { getBoardPrimaryColor } from "~/util/board-theme.server";
import { ICON_CACHE_CONTROL } from "./favicon";

/** The app's description, shown in install dialogs, per language. */
const DESCRIPTIONS = {
  nl: "Activiteiten, aankondigingen en je lidmaatschap, altijd bij de hand.",
  en: "Activities, announcements and your membership, always at hand.",
};

/**
 * Resource route for `/manifest.webmanifest`, which makes Koala installable as
 * an app ("Add to Home Screen"). Rendered on the server so the app's title bar
 * follows the board's color, and the description the visitor's language.
 */
export async function loader({ request }: { request: Request }) {
  const primary = await getBoardPrimaryColor();
  const lang = request.headers.get("Accept-Language")?.startsWith("nl")
    ? "nl"
    : "en";

  const manifest = {
    id: "/",
    name: "Koala",
    short_name: "Koala",
    description: DESCRIPTIONS[lang],
    lang,
    start_url: "/",
    scope: "/",
    display: "standalone",
    orientation: "portrait",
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
      Vary: "Accept-Language",
    },
  });
}
