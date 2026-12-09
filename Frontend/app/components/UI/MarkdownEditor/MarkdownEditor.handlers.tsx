import type { Editor } from "@tiptap/react";

/**
 * The part of the document a link is added to or edited in, with its current text and URL.
 * @property {number} from - Start of the range.
 * @property {number} to - End of the range.
 * @property {string} text - The text in the range.
 * @property {string} href - The URL of the existing link, or an empty string.
 */
export interface LinkSelection {
  from: number;
  to: number;
  text: string;
  href: string;
}

/**
 * Reads the link to edit: the whole link when the cursor is in one, otherwise the selection.
 *
 * @param {Editor} editor - The TipTap editor instance.
 * @returns {LinkSelection} The range with its text and URL.
 */
export const getLinkSelection = (editor: Editor): LinkSelection => {
  if (editor.isActive("link")) editor.commands.extendMarkRange("link");
  const { from, to } = editor.state.selection;
  return {
    from,
    to,
    text: editor.state.doc.textBetween(from, to, " "),
    href: (editor.getAttributes("link").href as string | undefined) ?? "",
  };
};

/**
 * Adds `https://` to a URL without a protocol, so `example.com` does not become a relative link.
 * Relative paths, anchors and URLs with a scheme (`mailto:`, ...) are kept as they are.
 *
 * @param {string} url - The URL as typed by the user.
 * @returns {string} The URL to link to.
 */
export const normalizeUrl = (url: string): string => {
  const trimmed = url.trim();
  return /^([a-z][a-z\d+.-]*:|\/|#)/i.test(trimmed)
    ? trimmed
    : `https://${trimmed}`;
};

/**
 * Turns the range into a link. When the text is unchanged only the link is set, so other
 * formatting in it (such as bold) stays; otherwise the range is replaced by the new text.
 * Without text, the URL itself is used as the text.
 *
 * @param {Editor} editor - The TipTap editor instance.
 * @param {LinkSelection} selection - The range as it was when the modal was opened.
 * @param {string} text - The link text entered by the user.
 * @param {string} url - The URL entered by the user.
 */
export const applyLink = (
  editor: Editor,
  selection: LinkSelection,
  text: string,
  url: string,
) => {
  const href = normalizeUrl(url);
  const label = text.trim() || url.trim();
  const range = { from: selection.from, to: selection.to };

  if (label === selection.text && range.from !== range.to) {
    editor.chain().focus().setTextSelection(range).setLink({ href }).run();
    return;
  }
  editor
    .chain()
    .focus()
    .insertContentAt(range, {
      type: "text",
      text: label,
      marks: [{ type: "link", attrs: { href } }],
    })
    .run();
};

/**
 * Removes the link from the range and keeps its text.
 *
 * @param {Editor} editor - The TipTap editor instance.
 * @param {LinkSelection} selection - The range of the link.
 */
export const removeLink = (editor: Editor, selection: LinkSelection) => {
  editor
    .chain()
    .focus()
    .setTextSelection({ from: selection.from, to: selection.to })
    .unsetLink()
    .run();
};
