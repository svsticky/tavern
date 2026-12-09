import { Editor } from "@tiptap/react";
import StarterKit from "@tiptap/starter-kit";
import { afterEach, describe, expect, it } from "vitest";
import {
  RawMarkdownBlock,
  RawMarkdownInline,
  SoftBreak,
} from "~/components/UI/MarkdownEditor/MarkdownNodes";
import { markdownToDoc } from "~/components/UI/MarkdownEditor/markdownConversion";

let editor: Editor;

const create = (content: Editor["options"]["content"]) => {
  editor = new Editor({
    extensions: [StarterKit, SoftBreak, RawMarkdownBlock, RawMarkdownInline],
    content,
  });
  return editor;
};

afterEach(() => editor?.destroy());

describe("MarkdownNodes", () => {
  it("renders a soft break as a space and raw markdown as its source", () => {
    create(markdownToDoc("een\ntwee ![x](y)\n\n| A |\n| - |"));
    expect(editor.getText()).toBe("een twee ![x](y)\n\n| A |\n| - |");
    expect(editor.getHTML()).toContain('<span data-soft-break=""> </span>');
    expect(editor.getHTML()).toContain(
      '<code data-raw-markdown="">![x](y)</code>',
    );
    expect(editor.getHTML()).toContain('<pre data-raw-markdown=""');
  });

  it("reads its own HTML back, so copy and paste keeps the nodes", () => {
    const html = create(
      markdownToDoc("een\ntwee ![x](y)\n\n<div>hoi</div>"),
    ).getHTML();
    editor.destroy();
    expect(create(html).getJSON()).toEqual(
      markdownToDoc("een\ntwee ![x](y)\n\n<div>hoi</div>"),
    );
  });
});
