import { describe, expect, it } from "vitest";
import MarkdownEditor from "~/components/UI/MarkdownEditor/MarkdownEditor";
import { render, screen, waitFor } from "~/testUtils";

function hiddenField(container: HTMLElement, name: string) {
  return container.querySelector(
    `input[name="${name}"]`,
  ) as HTMLInputElement | null;
}

describe("MarkdownEditor", () => {
  it("renders the label, required asterisk and counter for the initial markdown", () => {
    render(
      <MarkdownEditor
        label="Description"
        required
        maxLength={100}
        defaultValue="**hi**"
      />,
    );
    expect(screen.getByText("Description")).toBeInTheDocument();
    expect(screen.getByText("*")).toBeInTheDocument();
    expect(screen.getByTestId("char-counter")).toHaveTextContent("6 / 100");
  });

  it("renders the initial markdown as formatted text", async () => {
    render(<MarkdownEditor label="Description" defaultValue="**bold** text" />);
    const strong = await screen.findByText("bold");
    expect(strong.tagName).toBe("STRONG");
  });

  it("mirrors the markdown into a named form field", () => {
    const { container } = render(
      <MarkdownEditor name="Content" defaultValue="# Title" required />,
    );
    const field = hiddenField(container, "Content");
    expect(field).toHaveValue("# Title");
    expect(field).toBeRequired();
  });

  it("marks the form field invalid when the markdown exceeds the maximum", async () => {
    const { container } = render(
      <MarkdownEditor name="Content" maxLength={3} defaultValue="too long" />,
    );
    await waitFor(() =>
      expect(hiddenField(container, "Content")?.validity.valid).toBe(false),
    );
    expect(screen.getByTestId("char-counter")).toHaveClass("text-red-600");
  });

  it("renders the formatting toolbar", () => {
    render(<MarkdownEditor label="Description" />);
    for (const name of [
      "heading_1",
      "heading_2",
      "bold",
      "italic",
      "strikethrough",
      "ordered_list",
      "bullet_list",
      "link",
      "clear_formatting",
    ]) {
      expect(screen.getByRole("button", { name })).toBeInTheDocument();
    }
  });

  it("disables the toolbar when disabled", () => {
    render(<MarkdownEditor label="Description" disabled />);
    expect(screen.getByRole("button", { name: "bold" })).toBeDisabled();
  });
});
