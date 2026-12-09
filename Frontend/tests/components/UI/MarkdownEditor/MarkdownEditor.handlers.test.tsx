import { Editor } from "@tiptap/react";
import StarterKit from "@tiptap/starter-kit";
import { afterEach, describe, expect, it } from "vitest";
import {
  applyLink,
  getLinkSelection,
  normalizeUrl,
  removeLink,
} from "~/components/UI/MarkdownEditor/MarkdownEditor.handlers";

let editor: Editor;

const create = (content: string) => {
  editor = new Editor({
    extensions: [StarterKit.configure({ link: { openOnClick: false } })],
    content,
  });
  return editor;
};

afterEach(() => editor?.destroy());

describe("getLinkSelection", () => {
  it("returns the selected text without a link", () => {
    create("<p>hallo wereld</p>");
    editor.commands.setTextSelection({ from: 7, to: 13 });
    expect(getLinkSelection(editor)).toEqual({
      from: 7,
      to: 13,
      text: "wereld",
      href: "",
    });
  });

  it("returns the whole link when the cursor is in it", () => {
    create('<p>ga naar <a href="https://example.com">de site</a> nu</p>');
    editor.commands.setTextSelection(12);
    expect(getLinkSelection(editor)).toEqual({
      from: 9,
      to: 16,
      text: "de site",
      href: "https://example.com",
    });
  });
});

describe("normalizeUrl", () => {
  it.each([
    ["example.com", "https://example.com"],
    ["  https://example.com ", "https://example.com"],
    ["http://example.com", "http://example.com"],
    ["mailto:bestuur@example.com", "mailto:bestuur@example.com"],
    ["/activities/1", "/activities/1"],
    ["#top", "#top"],
  ])("turns %s into %s", (url, expected) => {
    expect(normalizeUrl(url)).toBe(expected);
  });
});

describe("applyLink", () => {
  it("keeps the formatting when only the URL is set", () => {
    create("<p><strong>vet</strong></p>");
    editor.commands.setTextSelection({ from: 1, to: 4 });
    applyLink(editor, getLinkSelection(editor), "vet", "example.com");
    expect(editor.getHTML()).toContain('href="https://example.com"');
    expect(editor.getHTML()).toContain("<strong>vet</strong>");
  });

  it("replaces the selection when the text changes", () => {
    create("<p>hallo wereld</p>");
    editor.commands.setTextSelection({ from: 7, to: 13 });
    applyLink(editor, getLinkSelection(editor), "Tavern", "https://x.nl");
    expect(editor.getText()).toBe("hallo Tavern");
    expect(editor.getHTML()).toContain('<a target="_blank"');
    expect(editor.getHTML()).toContain(">Tavern</a>");
  });

  it("uses the URL as text when no text is given", () => {
    create("<p></p>");
    editor.commands.setTextSelection(1);
    applyLink(editor, getLinkSelection(editor), "", "https://x.nl");
    expect(editor.getText()).toBe("https://x.nl");
    expect(editor.isActive("link")).toBe(true);
  });
});

describe("removeLink", () => {
  it("removes the link and keeps its text", () => {
    create('<p><a href="https://example.com">site</a></p>');
    editor.commands.setTextSelection(2);
    removeLink(editor, getLinkSelection(editor));
    expect(editor.getHTML()).toBe("<p>site</p>");
  });
});
