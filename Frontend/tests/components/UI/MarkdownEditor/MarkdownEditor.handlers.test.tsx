import type { Editor } from "@tiptap/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import {
  getEditorMarkdown,
  handleSetLink,
} from "~/components/UI/MarkdownEditor/MarkdownEditor.handlers";

function mockEditor(href?: string) {
  const chain = {
    focus: vi.fn().mockReturnThis(),
    extendMarkRange: vi.fn().mockReturnThis(),
    setLink: vi.fn().mockReturnThis(),
    unsetLink: vi.fn().mockReturnThis(),
    run: vi.fn(),
  };
  const editor = {
    getAttributes: vi.fn(() => ({ href })),
    chain: vi.fn(() => chain),
  } as unknown as Editor;
  return { editor, chain };
}

describe("getEditorMarkdown", () => {
  it("returns an empty string for an empty editor", () => {
    const editor = {
      isEmpty: true,
      getMarkdown: () => "\n",
    } as unknown as Editor;
    expect(getEditorMarkdown(editor)).toBe("");
  });

  it("returns the markdown of a filled editor", () => {
    const editor = {
      isEmpty: false,
      getMarkdown: () => "**hi**",
    } as unknown as Editor;
    expect(getEditorMarkdown(editor)).toBe("**hi**");
  });
});

describe("handleSetLink", () => {
  afterEach(() => vi.restoreAllMocks());

  it("does nothing without an editor", () => {
    const prompt = vi.spyOn(window, "prompt");
    handleSetLink(null);
    expect(prompt).not.toHaveBeenCalled();
  });

  it("does nothing when the prompt is cancelled", () => {
    vi.spyOn(window, "prompt").mockReturnValue(null);
    const { editor } = mockEditor();
    handleSetLink(editor);
    expect(editor.chain).not.toHaveBeenCalled();
  });

  it("prefills the prompt with the existing link and applies the trimmed url", () => {
    const prompt = vi
      .spyOn(window, "prompt")
      .mockReturnValue("  https://new.example  ");
    const { editor, chain } = mockEditor("https://old.example");
    handleSetLink(editor);
    expect(prompt).toHaveBeenCalledWith(
      "enter_link_url",
      "https://old.example",
    );
    expect(chain.setLink).toHaveBeenCalledWith({ href: "https://new.example" });
    expect(chain.run).toHaveBeenCalled();
  });

  it("removes the link when the url is left empty", () => {
    vi.spyOn(window, "prompt").mockReturnValue(" ");
    const { editor, chain } = mockEditor("https://old.example");
    handleSetLink(editor);
    expect(chain.unsetLink).toHaveBeenCalled();
    expect(chain.setLink).not.toHaveBeenCalled();
  });
});
