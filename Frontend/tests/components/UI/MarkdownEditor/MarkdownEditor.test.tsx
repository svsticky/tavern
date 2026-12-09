import type { Editor } from "@tiptap/react";
import { describe, expect, it, vi } from "vitest";
import MarkdownEditor from "~/components/UI/MarkdownEditor/MarkdownEditor";
import { fireEvent, render, screen, waitFor } from "~/testUtils";

function hiddenField(container: HTMLElement, name: string) {
  return container.querySelector(
    `input[name="${name}"]`,
  ) as HTMLInputElement | null;
}

const toggleWysiwyg = () =>
  fireEvent.click(screen.getByRole("button", { name: "wysiwyg_mode" }));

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

  it("starts with the markdown and only the WYSIWYG button", () => {
    render(<MarkdownEditor label="Description" defaultValue="**bold** text" />);
    expect(screen.getByRole("textbox", { name: "Description" })).toHaveValue(
      "**bold** text",
    );
    expect(screen.getAllByRole("button")).toHaveLength(1);
    expect(
      screen.getByRole("button", { name: "wysiwyg_mode" }),
    ).toHaveAttribute("aria-pressed", "false");
  });

  it("renders the markdown as formatted text in the WYSIWYG mode", async () => {
    render(<MarkdownEditor label="Description" defaultValue="**bold** text" />);
    toggleWysiwyg();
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

  it("renders the formatting toolbar in the WYSIWYG mode", () => {
    render(<MarkdownEditor label="Description" />);
    toggleWysiwyg();
    for (const name of [
      "text_style",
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

  it("only offers text formatting in the inline variant", () => {
    render(<MarkdownEditor label="Short" variant="inline" />);
    toggleWysiwyg();
    expect(screen.getByRole("button", { name: "bold" })).toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: "text_style" }),
    ).not.toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: "bullet_list" }),
    ).not.toBeInTheDocument();
  });

  it("writes markdown to the form field and counts it on change", async () => {
    const onChange = vi.fn();
    const onFormChange = vi.fn();
    const { container } = render(
      <form onChange={onFormChange}>
        <MarkdownEditor
          name="Content"
          maxLength={100}
          defaultValue="hi"
          onChange={onChange}
        />
      </form>,
    );
    toggleWysiwyg();
    await waitFor(() =>
      expect(container.querySelector(".ProseMirror")).not.toBeNull(),
    );
    const editor = container.querySelector(".ProseMirror") as HTMLElement & {
      editor: Editor;
    };
    editor.editor.commands.setTextSelection({ from: 1, to: 3 });
    fireEvent.click(screen.getByRole("button", { name: "bold" }));

    await waitFor(() =>
      expect(hiddenField(container, "Content")).toHaveValue("**hi**"),
    );
    expect(onChange).toHaveBeenLastCalledWith("**hi**");
    expect(onFormChange).toHaveBeenCalled();
    expect(screen.getByTestId("char-counter")).toHaveTextContent("6 / 100");
  });

  it("switches between markdown and formatted text", async () => {
    const { container } = render(
      <MarkdownEditor name="Content" maxLength={100} defaultValue="**hi**" />,
    );
    const source = screen.getByRole("textbox", { name: "" });
    fireEvent.change(source, { target: { value: "*hoi*" } });
    expect(hiddenField(container, "Content")).toHaveValue("*hoi*");
    expect(screen.getByTestId("char-counter")).toHaveTextContent("5 / 100");

    toggleWysiwyg();
    expect((await screen.findByText("hoi")).tagName).toBe("EM");
    expect(
      screen.getByRole("button", { name: "wysiwyg_mode" }),
    ).toHaveAttribute("aria-pressed", "true");

    toggleWysiwyg();
    expect(screen.getByRole("textbox", { name: "" })).toHaveValue("*hoi*");
  });

  it("disables the editor when disabled", () => {
    render(<MarkdownEditor label="Description" disabled />);
    expect(screen.getByRole("textbox", { name: "Description" })).toBeDisabled();
    expect(screen.getByRole("button", { name: "wysiwyg_mode" })).toBeDisabled();
  });
});
