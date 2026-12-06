import type { Editor } from "@tiptap/react";
import { t } from "i18next";

/**
 * Reads the editor's content as markdown. An empty editor yields an empty string,
 * so required-field validation and the character counter treat it as empty.
 *
 * @param {Editor} editor - The TipTap editor instance.
 * @returns {string} The markdown content of the editor.
 */
export const getEditorMarkdown = (editor: Editor): string =>
  editor.isEmpty ? "" : editor.getMarkdown();

/**
 * Asks the user for a URL and applies it as a link to the current selection.
 * The prompt is prefilled with the existing link, an empty answer removes the link
 * and cancelling leaves the content untouched.
 *
 * @param {Editor | null} editor - The TipTap editor instance.
 */
export const handleSetLink = (editor: Editor | null) => {
  if (!editor) return;

  const previous = editor.getAttributes("link").href as string | undefined;
  const url = window.prompt(t("enter_link_url"), previous ?? "https://");
  if (url === null) return;

  const chain = editor.chain().focus().extendMarkRange("link");
  if (url.trim() === "") {
    chain.unsetLink().run();
  } else {
    chain.setLink({ href: url.trim() }).run();
  }
};
