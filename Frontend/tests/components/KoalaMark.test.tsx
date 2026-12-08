import { render } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import KoalaMark, {
  KOALA_MARK_DARK_MODE_STYLE,
  KOALA_MARK_PATHS,
  koalaMarkAdaptiveSvgString,
  koalaMarkPathsMarkup,
  koalaMarkSvgString,
} from "~/components/KoalaMark";

describe("KoalaMark", () => {
  it("renders every path of the logo", () => {
    const { container } = render(
      <svg aria-hidden="true">
        <KoalaMark />
      </svg>,
    );
    expect(container.querySelectorAll("path")).toHaveLength(
      KOALA_MARK_PATHS.length,
    );
  });

  it("tints the ears with the board's primary color by default", () => {
    const { container } = render(
      <svg aria-hidden="true">
        <KoalaMark />
      </svg>,
    );
    const fills = Array.from(container.querySelectorAll("path")).map((p) =>
      p.getAttribute("fill"),
    );
    expect(fills.filter((f) => f === "var(--board-primary)")).toHaveLength(2);
  });

  it("tints the ears with a custom primary color", () => {
    const { container } = render(
      <svg aria-hidden="true">
        <KoalaMark primary="#123456" />
      </svg>,
    );
    const fills = Array.from(container.querySelectorAll("path")).map((p) =>
      p.getAttribute("fill"),
    );
    expect(fills.filter((f) => f === "#123456")).toHaveLength(2);
    expect(fills).not.toContain("var(--board-primary)");
  });
});

describe("koalaMarkSvgString", () => {
  it("builds a standalone svg with a concrete primary color", () => {
    const svg = koalaMarkSvgString("#abcdef", false);
    expect(svg.startsWith("<svg")).toBe(true);
    expect(svg).toContain('xmlns="http://www.w3.org/2000/svg"');
    expect(svg.match(/<path /g)).toHaveLength(KOALA_MARK_PATHS.length);
    expect(svg.match(/fill="#abcdef"/g)).toHaveLength(2);
    expect(svg).not.toContain("var(--board-primary)");
  });
});

describe("koalaMarkPathsMarkup", () => {
  it("builds only paths, with the primary color on the ears", () => {
    const markup = koalaMarkPathsMarkup("#abcdef");
    expect(markup.startsWith("<path")).toBe(true);
    expect(markup).not.toContain("<svg");
    expect(markup.match(/fill="#abcdef"/g)).toHaveLength(2);
    expect(markup).not.toContain("class=");
  });

  it("marks the dark outlines with a class when adaptive", () => {
    const markup = koalaMarkPathsMarkup("#abcdef", true);
    expect(markup).toContain('fill="#383735" class="k-f5f5f4"');
    expect(markup).toContain('fill="#292623" class="k-e7e5e4"');
  });
});

describe("koalaMarkAdaptiveSvgString", () => {
  it("turns the outlines light in dark mode through a media query", () => {
    const svg = koalaMarkAdaptiveSvgString("#abcdef");
    expect(svg.startsWith("<svg")).toBe(true);
    expect(svg).toContain(KOALA_MARK_DARK_MODE_STYLE);
    expect(KOALA_MARK_DARK_MODE_STYLE).toContain(
      "@media (prefers-color-scheme: dark)",
    );
    expect(KOALA_MARK_DARK_MODE_STYLE).toContain(".k-f5f5f4{fill:#f5f5f4}");
    expect(svg.match(/<path /g)).toHaveLength(KOALA_MARK_PATHS.length);
  });
});
