import { type Editor, useEditorState } from "@tiptap/react";
import { t } from "i18next";
import {
  Bold,
  Heading1,
  Heading2,
  Italic,
  Link as LinkIcon,
  List,
  ListOrdered,
  RemoveFormatting,
  Strikethrough,
} from "lucide-react";
import { handleSetLink } from "./MarkdownEditor.handlers";
import ToolbarButton from "./ToolbarButton";
import ToolbarSeparator from "./ToolbarSeparator";

/**
 * Props for the MarkdownToolbar component.
 * @interface MarkdownToolbarProps
 * @property {Editor | null} editor - The TipTap editor the toolbar controls.
 * @property {boolean} [disabled] - Disables every button.
 */
interface MarkdownToolbarProps {
  editor: Editor | null;
  disabled?: boolean;
}

/**
 * The formatting toolbar of the MarkdownEditor. It offers the same set of options as the
 * mail editor (headings, bold, italic, lists, links, clear formatting), limited to what
 * markdown can express, and highlights the options that apply to the current selection.
 *
 * @component
 * @param {MarkdownToolbarProps} props - The component properties.
 */
export default function MarkdownToolbar({
  editor,
  disabled = false,
}: MarkdownToolbarProps) {
  const active = useEditorState({
    editor,
    selector: ({ editor }) => ({
      h1: editor?.isActive("heading", { level: 1 }) ?? false,
      h2: editor?.isActive("heading", { level: 2 }) ?? false,
      bold: editor?.isActive("bold") ?? false,
      italic: editor?.isActive("italic") ?? false,
      strike: editor?.isActive("strike") ?? false,
      bulletList: editor?.isActive("bulletList") ?? false,
      orderedList: editor?.isActive("orderedList") ?? false,
      link: editor?.isActive("link") ?? false,
    }),
  });

  const chain = () => editor?.chain().focus();

  return (
    <div className="flex flex-wrap gap-1 border-b border-gray-200 bg-gray-50 p-1">
      <ToolbarButton
        title={t("heading_1")}
        active={active?.h1}
        disabled={disabled}
        onClick={() => chain()?.toggleHeading({ level: 1 }).run()}
      >
        <Heading1 size={18} />
      </ToolbarButton>
      <ToolbarButton
        title={t("heading_2")}
        active={active?.h2}
        disabled={disabled}
        onClick={() => chain()?.toggleHeading({ level: 2 }).run()}
      >
        <Heading2 size={18} />
      </ToolbarButton>
      <ToolbarSeparator />
      <ToolbarButton
        title={t("bold")}
        active={active?.bold}
        disabled={disabled}
        onClick={() => chain()?.toggleBold().run()}
      >
        <Bold size={18} />
      </ToolbarButton>
      <ToolbarButton
        title={t("italic")}
        active={active?.italic}
        disabled={disabled}
        onClick={() => chain()?.toggleItalic().run()}
      >
        <Italic size={18} />
      </ToolbarButton>
      <ToolbarButton
        title={t("strikethrough")}
        active={active?.strike}
        disabled={disabled}
        onClick={() => chain()?.toggleStrike().run()}
      >
        <Strikethrough size={18} />
      </ToolbarButton>
      <ToolbarSeparator />
      <ToolbarButton
        title={t("ordered_list")}
        active={active?.orderedList}
        disabled={disabled}
        onClick={() => chain()?.toggleOrderedList().run()}
      >
        <ListOrdered size={18} />
      </ToolbarButton>
      <ToolbarButton
        title={t("bullet_list")}
        active={active?.bulletList}
        disabled={disabled}
        onClick={() => chain()?.toggleBulletList().run()}
      >
        <List size={18} />
      </ToolbarButton>
      <ToolbarSeparator />
      <ToolbarButton
        title={t("link")}
        active={active?.link}
        disabled={disabled}
        onClick={() => handleSetLink(editor)}
      >
        <LinkIcon size={18} />
      </ToolbarButton>
      <ToolbarButton
        title={t("clear_formatting")}
        disabled={disabled}
        onClick={() => chain()?.unsetAllMarks().clearNodes().run()}
      >
        <RemoveFormatting size={18} />
      </ToolbarButton>
    </div>
  );
}
