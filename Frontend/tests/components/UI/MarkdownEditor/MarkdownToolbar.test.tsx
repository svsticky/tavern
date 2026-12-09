import { Editor } from "@tiptap/react";
import StarterKit from "@tiptap/starter-kit";
import { afterEach, describe, expect, it, vi } from "vitest";
import MarkdownToolbar from "~/components/UI/MarkdownEditor/MarkdownToolbar";
import { fireEvent, render, screen } from "~/testUtils";

let editor: Editor;

function setup(content = "<p>hello</p>") {
  editor = new Editor({ extensions: [StarterKit], content });
  editor.commands.setTextSelection({ from: 1, to: 6 });
  render(<MarkdownToolbar editor={editor} />);
}

const click = (name: string) =>
  fireEvent.click(screen.getByRole("button", { name }));

afterEach(() => {
  editor?.destroy();
  vi.restoreAllMocks();
});

describe("MarkdownToolbar", () => {
  it.each([
    ["bold", "bold", undefined],
    ["italic", "italic", undefined],
    ["strikethrough", "strike", undefined],
    ["ordered_list", "orderedList", undefined],
    ["bullet_list", "bulletList", undefined],
  ])("applies %s to the selection and marks the button as pressed", (button, type, attrs) => {
    setup();
    click(button);
    expect(editor.isActive(type, attrs)).toBe(true);
    expect(screen.getByRole("button", { name: button })).toHaveAttribute(
      "aria-pressed",
      "true",
    );
  });

  it.each([
    ["heading_1", 1],
    ["heading_2", 2],
  ] as const)("sets %s through the text style picker", (name, level) => {
    setup();
    click("text_style");
    click(name);
    expect(editor.isActive("heading", { level })).toBe(true);
    expect(screen.getByRole("button", { name: "text_style" })).toHaveAttribute(
      "data-value",
      String(level),
    );
    expect(screen.queryByRole("button", { name })).toBeNull();
  });

  it("turns a heading back into normal text and marks the current style", () => {
    setup("<h1>hello</h1>");
    click("text_style");
    expect(screen.getByRole("button", { name: "heading_1" })).toHaveClass(
      "ql-selected",
    );
    click("normal_text");
    expect(editor.isActive("heading")).toBe(false);
    expect(
      screen.getByRole("button", { name: "text_style" }),
    ).not.toHaveAttribute("data-value");
  });

  it("closes the text style picker when the focus leaves it", () => {
    setup();
    click("text_style");
    fireEvent.blur(screen.getByRole("button", { name: "text_style" }), {
      relatedTarget: document.body,
    });
    expect(screen.queryByRole("button", { name: "heading_1" })).toBeNull();
  });

  it("adds a link through the modal, prefilled with the selected text", () => {
    setup();
    click("link");
    expect(
      screen.getByRole("heading", { name: "add_link" }),
    ).toBeInTheDocument();
    expect(screen.getByLabelText("text")).toHaveValue("hello");
    fireEvent.change(screen.getByLabelText(/^url/), {
      target: { value: "example.com" },
    });
    click("save");
    expect(editor.isActive("link", { href: "https://example.com" })).toBe(true);
    expect(screen.queryByRole("heading", { name: "add_link" })).toBeNull();
  });

  it("does not submit the form the editor is in", () => {
    const onSubmit = vi.fn();
    editor = new Editor({ extensions: [StarterKit], content: "<p>hello</p>" });
    render(
      <form onSubmit={onSubmit}>
        <MarkdownToolbar editor={editor} />
      </form>,
    );
    click("link");
    fireEvent.change(screen.getByLabelText(/^url/), {
      target: { value: "https://example.com" },
    });
    click("save");
    expect(onSubmit).not.toHaveBeenCalled();
  });

  it("edits and removes an existing link", () => {
    setup('<p><a href="https://example.com">hello</a></p>');
    editor.commands.setTextSelection(2);
    click("link");
    expect(
      screen.getByRole("heading", { name: "edit_link" }),
    ).toBeInTheDocument();
    expect(screen.getByLabelText(/^url/)).toHaveValue("https://example.com");
    click("remove_link");
    expect(editor.isActive("link")).toBe(false);
    expect(editor.getText()).toBe("hello");
  });

  it("closes the modal without changes on cancel", () => {
    setup();
    click("link");
    click("cancel");
    expect(screen.queryByRole("heading", { name: "add_link" })).toBeNull();
    expect(editor.isActive("link")).toBe(false);
  });

  it("clears marks and block formatting", () => {
    setup("<h1><strong>hello</strong></h1>");
    click("clear_formatting");
    expect(editor.isActive("bold")).toBe(false);
    expect(editor.isActive("heading")).toBe(false);
  });

  it("disables every button when disabled", () => {
    editor = new Editor({ extensions: [StarterKit] });
    render(<MarkdownToolbar editor={editor} disabled />);
    for (const button of screen.getAllByRole("button")) {
      expect(button).toBeDisabled();
    }
  });

  it("renders without an editor", () => {
    render(<MarkdownToolbar editor={null} />);
    click("bold");
    expect(screen.getByRole("button", { name: "bold" })).toHaveAttribute(
      "aria-pressed",
      "false",
    );
  });
});
