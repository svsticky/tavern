import { describe, expect, it } from "vitest";
import {
  docToMarkdown,
  INLINE_NODES,
  markdownToDoc,
  plainText,
} from "~/components/UI/MarkdownEditor/markdownConversion";

const roundTrip = (markdown: string, nodes?: Set<string>) =>
  docToMarkdown(markdownToDoc(markdown, nodes));

describe("markdown round trip", () => {
  it.each([
    ["plain text", "Gewoon een zin."],
    ["paragraphs", "Eerste alinea.\n\nTweede alinea."],
    ["soft line break", "Regel een\nregel twee"],
    ["hard line break", "Regel een  \nregel twee"],
    ["bold, italic and strikethrough", "**vet**, *cursief* en ~~doorgehaald~~"],
    ["nested marks", "**vet en _cursief_**"],
    ["link", "[Tavern](https://example.com)"],
    ["link with formatting", "[**Tavern**](https://example.com)"],
    ["inline code", "Gebruik `code` hier"],
    ["headings", "# Kop 1\n\n## Kop 2\n\n### Kop 3"],
    ["bullet list", "- een\n- twee"],
    ["ordered list", "3. drie\n4. vier"],
    ["nested list", "- een\n  - twee"],
    ["blockquote", "> citaat"],
    ["code block", "```js\nconst a = 1;\n```"],
    ["thematic break", "boven\n\n---\n\nonder"],
    ["table", "| A | B |\n| - | - |\n| 1 | 2 |"],
    ["image", "Kijk: ![poster](https://example.com/p.png)"],
    ["html", "<div>hoi</div>"],
    ["task list", "- [ ] taak\n- [x] klaar"],
  ])("keeps %s unchanged", (_, markdown) => {
    expect(roundTrip(markdown)).toBe(markdown);
  });

  it("keeps headings and lists as raw markdown in the inline editor", () => {
    const markdown = "# Kop\n\n- een\n- twee\n\nmet **vet**";
    const doc = markdownToDoc(markdown, INLINE_NODES);
    expect(doc.content?.map((node) => node.type)).toEqual([
      "rawMarkdownBlock",
      "rawMarkdownBlock",
      "paragraph",
    ]);
    expect(docToMarkdown(doc)).toBe(markdown);
  });

  it("returns an empty string for an empty document", () => {
    expect(roundTrip("")).toBe("");
    expect(markdownToDoc("").content).toEqual([{ type: "paragraph" }]);
  });

  it("keeps a document with only a thematic break", () => {
    expect(roundTrip("---")).toBe("---");
  });
});

describe("docToMarkdown", () => {
  it("moves spaces at the edges of a mark out of it", () => {
    const doc = {
      type: "doc",
      content: [
        {
          type: "paragraph",
          content: [
            { type: "text", text: "een" },
            { type: "text", text: " vet ", marks: [{ type: "bold" }] },
            { type: "text", text: "woord" },
          ],
        },
      ],
    };
    expect(docToMarkdown(doc)).toBe("een **vet** woord");
  });

  it("nests marks that span several text nodes", () => {
    const doc = {
      type: "doc",
      content: [
        {
          type: "paragraph",
          content: [
            { type: "text", text: "a ", marks: [{ type: "bold" }] },
            {
              type: "text",
              text: "b",
              marks: [{ type: "bold" }, { type: "italic" }],
            },
          ],
        },
      ],
    };
    expect(docToMarkdown(doc)).toBe("**a _b_**");
  });

  it("escapes markdown characters typed as text", () => {
    const doc = {
      type: "doc",
      content: [
        {
          type: "paragraph",
          content: [{ type: "text", text: "*geen* opmaak" }],
        },
      ],
    };
    expect(markdownToDoc(docToMarkdown(doc))).toEqual(doc);
  });
});

describe("plainText", () => {
  it("counts the visible text without formatting characters", () => {
    expect(
      plainText(markdownToDoc("**Vet** en [link](https://example.com)")),
    ).toBe("Vet en link");
  });

  it("counts a line break between blocks as one character", () => {
    expect(plainText(markdownToDoc("# Kop\n\n- een\n- twee"))).toBe(
      "Kop\neen\ntwee",
    );
  });

  it("shows a soft line break as a space and a hard one as a line break", () => {
    expect(plainText(markdownToDoc("a\nb  \nc"))).toBe("a b\nc");
  });

  it("counts raw markdown as written", () => {
    expect(plainText(markdownToDoc("![x](y)"))).toBe("![x](y)");
  });
});
