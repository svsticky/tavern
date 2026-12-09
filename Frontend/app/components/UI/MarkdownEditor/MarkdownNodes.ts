import { Node } from "@tiptap/react";

/**
 * A single line break inside a markdown paragraph. Markdown shows it as a space, so the
 * editor does too, but it is written back as a line break so the stored text stays the same.
 */
export const SoftBreak = Node.create({
  name: "softBreak",
  group: "inline",
  inline: true,
  atom: true,
  selectable: false,
  renderText: () => " ",
  parseHTML: () => [{ tag: "span[data-soft-break]" }],
  renderHTML: () => ["span", { "data-soft-break": "" }, " "],
});

const rawAttributes = {
  source: {
    default: "",
    parseHTML: (element: HTMLElement) => element.textContent ?? "",
  },
};

/**
 * Markdown the editor cannot show as formatted text (a table, an HTML block, ...). It is shown
 * as its markdown source and kept unchanged, so saving never loses it.
 */
export const RawMarkdownBlock = Node.create({
  name: "rawMarkdownBlock",
  group: "block",
  atom: true,
  addAttributes: () => rawAttributes,
  renderText: ({ node }) => node.attrs.source,
  parseHTML: () => [{ tag: "pre[data-raw-markdown]", priority: 60 }],
  renderHTML: ({ node }) => [
    "pre",
    { "data-raw-markdown": "", class: "whitespace-pre-wrap" },
    node.attrs.source,
  ],
});

/** The inline counterpart of {@link RawMarkdownBlock}, such as an image. */
export const RawMarkdownInline = Node.create({
  name: "rawMarkdownInline",
  group: "inline",
  inline: true,
  atom: true,
  addAttributes: () => rawAttributes,
  renderText: ({ node }) => node.attrs.source,
  parseHTML: () => [{ tag: "code[data-raw-markdown]", priority: 60 }],
  renderHTML: ({ node }) => [
    "code",
    { "data-raw-markdown": "" },
    node.attrs.source,
  ],
});
