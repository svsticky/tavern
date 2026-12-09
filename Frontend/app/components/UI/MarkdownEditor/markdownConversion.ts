import type { JSONContent } from "@tiptap/react";
import type {
  BlockContent,
  ListItem,
  Nodes,
  PhrasingContent,
  Root,
  RootContent,
} from "mdast";
import remarkGfm from "remark-gfm";
import remarkParse from "remark-parse";
import remarkStringify from "remark-stringify";
import { unified } from "unified";

/*
 * Converts between markdown and the TipTap document of the MarkdownEditor.
 *
 * Both directions go through remark (mdast) with remark-gfm: the same parser `react-markdown`
 * uses in the `Markdown` component that displays the text. That way the editor interprets a
 * description exactly like the page that shows it. Markdown the editor cannot show (tables,
 * images, HTML, ...) is kept as raw markdown, so saving never loses it.
 */

type Mark = NonNullable<JSONContent["marks"]>[number];

/** Node types of the full editor. */
export const FULL_NODES = new Set([
  "heading",
  "bulletList",
  "orderedList",
  "listItem",
  "blockquote",
  "codeBlock",
  "horizontalRule",
]);

/** Node types of the inline editor, which only offers text formatting. */
export const INLINE_NODES = new Set<string>();

const processor = unified()
  .use(remarkParse)
  .use(remarkGfm)
  .use(remarkStringify, {
    bullet: "-",
    emphasis: "*",
    strong: "*",
    rule: "-",
    fences: true,
    listItemIndent: "one",
    // A hard break as two trailing spaces instead of a backslash, so text that is used
    // outside of markdown (such as the WhatsApp message) does not show a stray `\`.
    handlers: { break: () => "  \n" },
  });

const raw = (node: Nodes, source: string) =>
  source.slice(node.position?.start.offset, node.position?.end.offset);

const rawBlock = (source: string): JSONContent => ({
  type: "rawMarkdownBlock",
  attrs: { source },
});

/**
 * Parses markdown into a TipTap document.
 *
 * @param markdown - The markdown to parse.
 * @param nodes - The block node types the editor supports, besides paragraphs.
 * @returns The TipTap document.
 */
export function markdownToDoc(
  markdown: string,
  nodes: Set<string> = FULL_NODES,
): JSONContent {
  const tree = processor.parse(markdown) as Root;

  const inline = (children: PhrasingContent[], marks: Mark[]): JSONContent[] =>
    children.flatMap((child): JSONContent[] => {
      const withMark = (mark: Mark) =>
        inline((child as { children: PhrasingContent[] }).children, [
          ...marks,
          mark,
        ]);
      const text = (value: string, extra: Mark[] = []): JSONContent[] => {
        const all = [...marks, ...extra];
        return value.split("\n").flatMap((part, i) => [
          ...(i > 0 ? [{ type: "softBreak" }] : []),
          ...(part
            ? [
                {
                  type: "text",
                  text: part,
                  ...(all.length ? { marks: all } : {}),
                },
              ]
            : []),
        ]);
      };

      switch (child.type) {
        case "text":
          return text(child.value);
        case "strong":
          return withMark({ type: "bold" });
        case "emphasis":
          return withMark({ type: "italic" });
        case "delete":
          return withMark({ type: "strike" });
        case "link":
          return withMark({
            type: "link",
            attrs: { href: child.url, title: child.title ?? null },
          });
        case "inlineCode":
          return text(child.value, [{ type: "code" }]);
        case "break":
          return [{ type: "hardBreak" }];
        default:
          return [
            {
              type: "rawMarkdownInline",
              attrs: { source: raw(child, markdown) },
            },
          ];
      }
    });

  const block = (node: RootContent): JSONContent => {
    switch (node.type) {
      case "paragraph":
        return { type: "paragraph", content: inline(node.children, []) };
      case "heading":
        if (!nodes.has("heading")) break;
        return {
          type: "heading",
          attrs: { level: node.depth },
          content: inline(node.children, []),
        };
      case "list":
        // Task lists have no counterpart in the editor.
        if (
          !nodes.has(node.ordered ? "orderedList" : "bulletList") ||
          node.children.some((item) => item.checked != null)
        )
          break;
        return {
          type: node.ordered ? "orderedList" : "bulletList",
          ...(node.ordered ? { attrs: { start: node.start ?? 1 } } : {}),
          content: node.children.map((item: ListItem) => ({
            type: "listItem",
            content: blocks(item.children),
          })),
        };
      case "blockquote":
        if (!nodes.has("blockquote")) break;
        return { type: "blockquote", content: blocks(node.children) };
      case "code":
        if (!nodes.has("codeBlock")) break;
        return {
          type: "codeBlock",
          attrs: { language: node.lang ?? null },
          ...(node.value
            ? { content: [{ type: "text", text: node.value }] }
            : {}),
        };
      case "thematicBreak":
        if (!nodes.has("horizontalRule")) break;
        return { type: "horizontalRule" };
    }
    return rawBlock(raw(node, markdown));
  };

  const blocks = (children: RootContent[]): JSONContent[] => {
    const content = children.map(block);
    return content.length ? content : [{ type: "paragraph" }];
  };

  return { type: "doc", content: blocks(tree.children) };
}

/** The order in which marks are nested, outermost first. */
const MARK_ORDER = ["link", "bold", "italic", "strike"];

const sameMark = (a: Mark, b: Mark) =>
  a.type === b.type && JSON.stringify(a.attrs) === JSON.stringify(b.attrs);

/** A run of inline content with the marks still to apply to it. */
type Leaf = { node: PhrasingContent; marks: Mark[] };

function markNode(mark: Mark, children: PhrasingContent[]): PhrasingContent {
  switch (mark.type) {
    case "link":
      return {
        type: "link",
        url: mark.attrs?.href ?? "",
        title: mark.attrs?.title ?? null,
        children,
      };
    case "bold":
      return { type: "strong", children };
    case "italic":
      return { type: "emphasis", children };
    default:
      return { type: "delete", children };
  }
}

/**
 * Moves whitespace at the edges of a mark out of it: markdown cannot express `** bold**`,
 * so remark would otherwise write the space as `&#x20;`.
 */
function wrap(mark: Mark, children: PhrasingContent[]): PhrasingContent[] {
  const first = children[0];
  const last = children[children.length - 1];
  const before = first?.type === "text" ? first.value.match(/^\s*/)?.[0] : "";
  const after = last?.type === "text" ? last.value.match(/\s*$/)?.[0] : "";
  if (first?.type === "text" && before)
    first.value = first.value.slice(before.length);
  if (last?.type === "text" && after)
    last.value = last.value.slice(0, last.value.length - after.length);
  return [
    ...(before ? [{ type: "text", value: before } as PhrasingContent] : []),
    markNode(mark, children),
    ...(after ? [{ type: "text", value: after } as PhrasingContent] : []),
  ];
}

/** Nests runs that share a mark under one mdast node, so `**a *b***` stays one bold span. */
function group(leaves: Leaf[]): PhrasingContent[] {
  const out: PhrasingContent[] = [];
  let i = 0;
  while (i < leaves.length) {
    const outer = MARK_ORDER.map((type) =>
      leaves[i].marks.find((mark) => mark.type === type),
    ).find(Boolean);
    if (!outer) {
      out.push(leaves[i].node);
      i++;
      continue;
    }
    const run: Leaf[] = [];
    while (
      i < leaves.length &&
      leaves[i].marks.some((mark) => sameMark(mark, outer))
    ) {
      run.push({
        node: leaves[i].node,
        marks: leaves[i].marks.filter((mark) => !sameMark(mark, outer)),
      });
      i++;
    }
    out.push(...wrap(outer, group(run)));
  }
  return out;
}

function toPhrasing(content: JSONContent[] = []): PhrasingContent[] {
  const leaves = content.map((node): Leaf => {
    const marks = node.marks ?? [];
    switch (node.type) {
      case "hardBreak":
        return { node: { type: "break" }, marks };
      case "softBreak":
        return { node: { type: "text", value: "\n" }, marks };
      case "rawMarkdownInline":
        return {
          node: { type: "html", value: node.attrs?.source ?? "" },
          marks,
        };
      default:
        return marks.some((mark) => mark.type === "code")
          ? {
              node: { type: "inlineCode", value: node.text ?? "" },
              marks: marks.filter((mark) => mark.type !== "code"),
            }
          : { node: { type: "text", value: node.text ?? "" }, marks };
    }
  });
  // Adjacent plain text (e.g. around a soft break) is merged so remark escapes it as a whole.
  return group(leaves).reduce<PhrasingContent[]>((acc, node) => {
    const prev = acc[acc.length - 1];
    if (prev?.type === "text" && node.type === "text") prev.value += node.value;
    else acc.push(node);
    return acc;
  }, []);
}

function toBlock(node: JSONContent): RootContent {
  switch (node.type) {
    case "heading":
      return {
        type: "heading",
        depth: (node.attrs?.level ?? 1) as 1,
        children: toPhrasing(node.content),
      };
    case "bulletList":
    case "orderedList":
      return {
        type: "list",
        ordered: node.type === "orderedList",
        start: node.type === "orderedList" ? (node.attrs?.start ?? 1) : null,
        spread: false,
        children: (node.content ?? []).map((item) => ({
          type: "listItem",
          spread: false,
          children: (item.content ?? []).map(toBlock) as BlockContent[],
        })),
      };
    case "blockquote":
      return {
        type: "blockquote",
        children: (node.content ?? []).map(toBlock) as BlockContent[],
      };
    case "codeBlock":
      return {
        type: "code",
        lang: node.attrs?.language ?? null,
        value: (node.content ?? []).map((child) => child.text).join(""),
      };
    case "horizontalRule":
      return { type: "thematicBreak" };
    case "rawMarkdownBlock":
      return { type: "html", value: node.attrs?.source ?? "" };
    default:
      return { type: "paragraph", children: toPhrasing(node.content) };
  }
}

/**
 * Serialises a TipTap document to markdown. An empty document yields an empty string.
 *
 * @param doc - The TipTap document.
 * @returns The markdown.
 */
export function docToMarkdown(doc: JSONContent): string {
  if (plainText(doc) === "" && !hasNonText(doc)) return "";
  const tree: Root = {
    type: "root",
    children: (doc.content ?? []).map(toBlock),
  };
  return processor.stringify(tree).trimEnd();
}

const hasNonText = (node: JSONContent): boolean =>
  node.type === "horizontalRule" || (node.content ?? []).some(hasNonText);

/**
 * The text of a TipTap document as the reader sees it: no formatting characters, one
 * character for every line break between blocks.
 *
 * @param node - The TipTap document or node.
 * @returns The visible text.
 */
export function plainText(node: JSONContent): string {
  switch (node.type) {
    case "text":
      return node.text ?? "";
    case "hardBreak":
      return "\n";
    case "softBreak":
      return " ";
    case "rawMarkdownBlock":
    case "rawMarkdownInline":
      return node.attrs?.source ?? "";
    case "paragraph":
    case "heading":
    case "codeBlock":
      return (node.content ?? []).map(plainText).join("");
    default:
      return (node.content ?? []).map(plainText).join("\n");
  }
}
