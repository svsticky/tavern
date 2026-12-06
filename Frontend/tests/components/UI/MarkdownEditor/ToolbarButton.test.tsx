import { describe, expect, it, vi } from "vitest";
import ToolbarButton from "~/components/UI/MarkdownEditor/ToolbarButton";
import { fireEvent, render, screen } from "~/testUtils";

describe("ToolbarButton", () => {
  it("renders an accessible button that calls onClick", () => {
    const onClick = vi.fn();
    render(
      <ToolbarButton title="Bold" onClick={onClick}>
        B
      </ToolbarButton>,
    );
    const button = screen.getByRole("button", { name: "Bold" });
    fireEvent.click(button);
    expect(onClick).toHaveBeenCalledTimes(1);
    expect(button).toHaveAttribute("type", "button");
  });

  it("marks the button as pressed when active", () => {
    render(
      <ToolbarButton title="Bold" active onClick={vi.fn()}>
        B
      </ToolbarButton>,
    );
    expect(screen.getByRole("button", { name: "Bold" })).toHaveAttribute(
      "aria-pressed",
      "true",
    );
  });

  it("prevents mouse down so the editor keeps its selection", () => {
    render(
      <ToolbarButton title="Bold" onClick={vi.fn()}>
        B
      </ToolbarButton>,
    );
    const notPrevented = fireEvent.mouseDown(
      screen.getByRole("button", { name: "Bold" }),
    );
    expect(notPrevented).toBe(false);
  });
});
