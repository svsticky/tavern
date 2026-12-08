import { describe, expect, it } from "vitest";
import { APP_ICON_BACKGROUND, appIconSvg } from "~/util/app-icon";

describe("appIconSvg", () => {
  it("draws the koala with the board color on a solid background", () => {
    const svg = appIconSvg("#123456");
    expect(svg.startsWith("<svg")).toBe(true);
    expect(svg).toContain(
      `<rect width="1024" height="1024" fill="${APP_ICON_BACKGROUND}"/>`,
    );
    expect(svg.match(/fill="#123456"/g)).toHaveLength(2);
  });

  it("draws the koala smaller in the maskable icon, to stay in the safe zone", () => {
    const scaleOf = (svg: string) => Number(/scale\(([\d.]+)\)/.exec(svg)?.[1]);

    expect(scaleOf(appIconSvg("#123456", true))).toBeLessThan(
      scaleOf(appIconSvg("#123456")),
    );
    expect(scaleOf(appIconSvg("#123456", true))).toBeLessThanOrEqual(0.8);
  });
});
