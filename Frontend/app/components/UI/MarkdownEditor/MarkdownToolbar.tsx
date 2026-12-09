import { type Editor, useEditorState } from "@tiptap/react";
import { t } from "i18next";
import { type ReactNode, useState } from "react";
import "react-quill-new/dist/quill.snow.css";
import { cn } from "~/util/tailwind.util";
import LinkModal from "./LinkModal";
import {
  applyLink,
  getLinkSelection,
  type LinkSelection,
  removeLink,
} from "./MarkdownEditor.handlers";
import {
  BoldIcon,
  CleanIcon,
  DropdownIcon,
  EyeIcon,
  ItalicIcon,
  LinkIcon,
  ListBulletIcon,
  ListOrderedIcon,
  StrikeIcon,
} from "./QuillIcons";

/**
 * Props for the MarkdownToolbar component.
 * @interface MarkdownToolbarProps
 * @property {Editor | null} editor - The TipTap editor the toolbar controls.
 * @property {boolean} [disabled] - Disables every button.
 * @property {"full" | "inline"} [variant] - `inline` hides the heading picker and the list buttons.
 * @property {boolean} [sourceMode] - Whether the editor shows the markdown itself; hides the formatting buttons.
 * @property {() => void} [onToggleSourceMode] - Switches between formatted text and markdown.
 */
interface MarkdownToolbarProps {
  editor: Editor | null;
  disabled?: boolean;
  variant?: "full" | "inline";
  sourceMode?: boolean;
  onToggleSourceMode?: () => void;
}

/** Keeps the editor's selection when a toolbar control is clicked. */
const keepSelection = (e: React.MouseEvent) => e.preventDefault();

/**
 * A toolbar button in Quill's style: `ql-active` gives it Quill's active color.
 */
function QuillButton({
  title,
  active,
  disabled,
  onClick,
  children,
}: {
  title: string;
  active?: boolean;
  disabled: boolean;
  onClick: () => void;
  children: ReactNode;
}) {
  return (
    <button
      type="button"
      title={title}
      aria-label={title}
      aria-pressed={active}
      disabled={disabled}
      onMouseDown={keepSelection}
      onClick={onClick}
      className={cn(
        active && "ql-active",
        "disabled:cursor-not-allowed disabled:opacity-50",
      )}
    >
      {children}
    </button>
  );
}

/**
 * Quill's heading picker ("Normal", "Heading 1", "Heading 2"). Quill's CSS shows the names, the
 * `data-value` of the label and the items decides which one.
 */
function HeadingPicker({
  level,
  disabled,
  onSelect,
}: {
  level: number;
  disabled: boolean;
  onSelect: (level: number) => void;
}) {
  const [open, setOpen] = useState(false);
  const value = (lvl: number) => (lvl ? String(lvl) : undefined);
  const reset = "!float-none !h-auto !w-auto !bg-transparent";

  return (
    <span
      className={cn("ql-header ql-picker", open && "ql-expanded")}
      onBlur={(e) => {
        if (!e.currentTarget.contains(e.relatedTarget)) setOpen(false);
      }}
    >
      <button
        type="button"
        title={t("text_style")}
        aria-label={t("text_style")}
        aria-expanded={open}
        disabled={disabled}
        data-value={value(level)}
        onMouseDown={keepSelection}
        onClick={() => setOpen(!open)}
        className={cn(
          "ql-picker-label !h-full !w-full !p-0 !pl-2 !pr-0.5 !float-none text-left",
          level > 0 && "ql-active",
          "disabled:cursor-not-allowed disabled:opacity-50",
        )}
      >
        <DropdownIcon />
      </button>
      {open && (
        <span className="ql-picker-options">
          {[
            [1, "heading_1"],
            [2, "heading_2"],
            [0, "normal_text"],
          ].map(([lvl, name]) => (
            <button
              key={lvl}
              type="button"
              aria-label={t(name as string)}
              data-value={value(lvl as number)}
              onMouseDown={keepSelection}
              onClick={() => {
                onSelect(lvl as number);
                setOpen(false);
              }}
              className={cn(
                "ql-picker-item !p-0 !py-[5px]",
                reset,
                lvl === level && "ql-selected",
              )}
            />
          ))}
        </span>
      )}
    </span>
  );
}

/**
 * The formatting toolbar of the MarkdownEditor. It looks like the toolbar of the HtmlEditor
 * (the mail editor): it uses Quill's markup, CSS and icons. It offers the same options, limited
 * to what markdown can express, and highlights the options that apply to the current selection.
 * The `inline` variant only offers text formatting. The eye on the right turns the formatted
 * ("what you see is what you get") mode on and off; while it is off, only the eye is shown.
 *
 * @component
 * @param {MarkdownToolbarProps} props - The component properties.
 */
export default function MarkdownToolbar({
  editor,
  disabled = false,
  variant = "full",
  sourceMode = false,
  onToggleSourceMode,
}: MarkdownToolbarProps) {
  const [link, setLink] = useState<LinkSelection | null>(null);

  const active = useEditorState({
    editor,
    selector: ({ editor }) => ({
      level: editor?.isActive("heading", { level: 1 })
        ? 1
        : editor?.isActive("heading", { level: 2 })
          ? 2
          : 0,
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
    <>
      {/* Flex instead of Quill's floats, so the toolbar keeps its height when only the eye is shown. */}
      <div className="ql-toolbar ql-snow flex flex-wrap items-center">
        {!sourceMode && (
          <>
            {variant === "full" && (
              <span className="ql-formats">
                <HeadingPicker
                  level={active?.level ?? 0}
                  disabled={disabled}
                  onSelect={(level) =>
                    level
                      ? chain()
                          ?.setHeading({ level: level as 1 | 2 })
                          .run()
                      : chain()?.setParagraph().run()
                  }
                />
              </span>
            )}
            <span className="ql-formats">
              <QuillButton
                title={t("bold")}
                active={active?.bold}
                disabled={disabled}
                onClick={() => chain()?.toggleBold().run()}
              >
                <BoldIcon />
              </QuillButton>
              <QuillButton
                title={t("italic")}
                active={active?.italic}
                disabled={disabled}
                onClick={() => chain()?.toggleItalic().run()}
              >
                <ItalicIcon />
              </QuillButton>
              <QuillButton
                title={t("strikethrough")}
                active={active?.strike}
                disabled={disabled}
                onClick={() => chain()?.toggleStrike().run()}
              >
                <StrikeIcon />
              </QuillButton>
            </span>
            {variant === "full" && (
              <span className="ql-formats">
                <QuillButton
                  title={t("ordered_list")}
                  active={active?.orderedList}
                  disabled={disabled}
                  onClick={() => chain()?.toggleOrderedList().run()}
                >
                  <ListOrderedIcon />
                </QuillButton>
                <QuillButton
                  title={t("bullet_list")}
                  active={active?.bulletList}
                  disabled={disabled}
                  onClick={() => chain()?.toggleBulletList().run()}
                >
                  <ListBulletIcon />
                </QuillButton>
              </span>
            )}
            <span className="ql-formats">
              <QuillButton
                title={t("link")}
                active={active?.link}
                disabled={disabled}
                onClick={() => editor && setLink(getLinkSelection(editor))}
              >
                <LinkIcon />
              </QuillButton>
              <QuillButton
                title={t("clear_formatting")}
                disabled={disabled}
                onClick={() => chain()?.unsetAllMarks().clearNodes().run()}
              >
                <CleanIcon />
              </QuillButton>
            </span>
          </>
        )}
        <span className="ql-formats ml-auto !mr-0">
          <QuillButton
            title={t("wysiwyg_mode")}
            active={!sourceMode}
            disabled={disabled}
            onClick={() => onToggleSourceMode?.()}
          >
            <EyeIcon />
          </QuillButton>
        </span>
      </div>
      {editor && link && (
        <LinkModal
          text={link.text}
          href={link.href}
          onSave={(text, url) => {
            applyLink(editor, link, text, url);
            setLink(null);
          }}
          onRemove={() => {
            removeLink(editor, link);
            setLink(null);
          }}
          onClose={() => setLink(null)}
        />
      )}
    </>
  );
}
