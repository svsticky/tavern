import { Placeholder } from "@tiptap/extensions";
import { Markdown } from "@tiptap/markdown";
import { EditorContent, useEditor } from "@tiptap/react";
import StarterKit from "@tiptap/starter-kit";
import { t } from "i18next";
import { useEffect, useRef, useState } from "react";
import { cn } from "~/util/tailwind.util";
import FieldHeader from "../FieldHeader";
import { getEditorMarkdown } from "./MarkdownEditor.handlers";
import MarkdownToolbar from "./MarkdownToolbar";

/**
 * Props for the MarkdownEditor component.
 * @interface MarkdownEditorProps
 * @property {string} [label] - Text displayed above the editor.
 * @property {string} [name] - Form field name. When set, the markdown is mirrored into a hidden field so the editor works with `FormData`.
 * @property {string} [defaultValue] - Initial markdown content.
 * @property {(markdown: string) => void} [onChange] - Called with the markdown whenever the content changes.
 * @property {number} [maxLength] - Maximum number of markdown characters; shows a counter and blocks form submission when exceeded.
 * @property {boolean} [required] - Whether the field must be filled in before the form can be submitted.
 * @property {string} [placeholder] - Text shown while the editor is empty.
 * @property {boolean} [disabled] - Makes the editor read-only.
 */
interface MarkdownEditorProps {
  label?: string;
  name?: string;
  defaultValue?: string | null;
  onChange?: (markdown: string) => void;
  maxLength?: number;
  required?: boolean;
  placeholder?: string;
  disabled?: boolean;
}

/**
 * A "what you see is what you get" editor that reads and writes markdown.
 *
 * The user edits formatted text (headings, bold, lists, links, ...) like in the mail editor,
 * while the value that is submitted and stored is plain markdown. The character counter counts
 * the markdown, since that is what the server validates against the maximum length.
 *
 * Built on TipTap with `immediatelyRender: false`, so it is safe to render on the server.
 *
 * @component
 * @param {MarkdownEditorProps} props - The component properties.
 */
export default function MarkdownEditor({
  label,
  name,
  defaultValue,
  onChange,
  maxLength,
  required = false,
  placeholder,
  disabled = false,
}: MarkdownEditorProps) {
  const [markdown, setMarkdown] = useState<string>(defaultValue ?? "");
  const hiddenInputRef = useRef<HTMLInputElement>(null);
  const onChangeRef = useRef(onChange);
  onChangeRef.current = onChange;

  const editor = useEditor({
    immediatelyRender: false,
    editable: !disabled,
    extensions: [
      StarterKit.configure({
        // Markdown has no underline; keeping it would silently be lost on save.
        underline: false,
        link: {
          openOnClick: false,
          autolink: true,
          defaultProtocol: "https",
        },
      }),
      Placeholder.configure({ placeholder: placeholder ?? "" }),
      Markdown,
    ],
    content: defaultValue ?? "",
    contentType: "markdown",
    editorProps: {
      attributes: {
        class: "markdown-editor-content prose prose-sm max-w-none",
        ...(label ? { "aria-label": label } : {}),
      },
    },
    onUpdate: ({ editor }) => {
      const value = getEditorMarkdown(editor);
      setMarkdown(value);
      onChangeRef.current?.(value);
    },
  });

  useEffect(() => {
    editor?.setEditable(!disabled);
  }, [editor, disabled]);

  const tooLong = maxLength !== undefined && markdown.length > maxLength;

  useEffect(() => {
    hiddenInputRef.current?.setCustomValidity(
      tooLong ? t("markdown_too_long", { maxLength }) : "",
    );
  }, [tooLong, maxLength]);

  return (
    <div className="flex flex-col gap-1 w-full">
      <FieldHeader
        label={label}
        required={required}
        maxLength={maxLength}
        charCount={markdown.length}
      />

      <div
        className={cn(
          "relative rounded-md border border-gray-200 overflow-hidden transition-all focus-within:ring-2",
          tooLong && "border-red-400",
          disabled && "bg-gray-100 cursor-not-allowed text-gray-500",
        )}
      >
        <MarkdownToolbar editor={editor} disabled={disabled} />

        {editor ? (
          <EditorContent editor={editor} />
        ) : (
          <div className="min-h-48 p-3 text-gray-400 animate-pulse">
            {t("loading")}
          </div>
        )}

        {name && (
          // Visually hidden but still focusable by the browser, so native `required`
          // and custom validity messages show up when the form is submitted.
          <input
            ref={hiddenInputRef}
            type="text"
            name={name}
            value={markdown}
            required={required}
            onChange={() => {}}
            onFocus={() => editor?.commands.focus()}
            tabIndex={-1}
            aria-hidden="true"
            className="absolute bottom-0 left-1/2 h-px w-px opacity-0 pointer-events-none"
          />
        )}
      </div>

      <style>
        {`
          .markdown-editor-content {
            min-height: 12rem;
            padding: 0.75rem;
            outline: none;
            font-size: 16px;
          }
          .markdown-editor-content > :first-child { margin-top: 0; }
          .markdown-editor-content p.is-editor-empty:first-child::before {
            content: attr(data-placeholder);
            color: #9ca3af;
            float: left;
            height: 0;
            pointer-events: none;
          }
        `}
      </style>
    </div>
  );
}
