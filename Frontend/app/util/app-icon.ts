import { koalaMarkPathsMarkup } from "~/components/KoalaMark";

/** The background of the installed app's icon and splash screen. */
export const APP_ICON_BACKGROUND = "#ffffff";

/**
 * Builds the installed app's icon: the Koala mark on a white square, because
 * home screens show a transparent icon on black or on a random color.
 *
 * @param primary - The board color, used for the koala's ears.
 * @param maskable - Android crops "maskable" icons to a circle or squircle,
 * so the koala is drawn smaller to stay inside that safe zone.
 */
export const appIconSvg = (primary: string, maskable = false) => {
  // The mark fills its 1024 box edge to edge; scale it into the icon with a margin.
  const scale = maskable ? 0.62 : 0.84;
  const offset = (1024 * (1 - scale)) / 2;

  return `<svg version="1.1" width="1024" height="1024" viewBox="0 0 1024 1024" xmlns="http://www.w3.org/2000/svg"><rect width="1024" height="1024" fill="${APP_ICON_BACKGROUND}"/><g transform="translate(${offset} ${offset}) scale(${scale})">${koalaMarkPathsMarkup(primary)}</g></svg>`;
};
