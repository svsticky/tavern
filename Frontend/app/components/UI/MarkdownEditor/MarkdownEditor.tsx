import { Placeholder } from "@tiptap/extensions";
import { EditorContent, useEditor } from "@tiptap/react";
import StarterKit from "@tiptap/starter-kit";
import { t } from "i18next";
import { useEffect, useRef, useState } from "react";
import { cn } from "~/util/tailwind.util";
import FieldHeader from "../FieldHeader";
import { markdownClassName } from "../Markdown";
import {
  RawMarkdownBlock,
  RawMarkdownInline,
  SoftBreak,
} from "./MarkdownNodes";
import MarkdownToolbar from "./MarkdownToolbar";
import {
  docToMarkdown,
  FULL_NODES,
  INLINE_NODES,
  markdownToDoc,
} from "./markdownConversion";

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
 * @property {"full" | "inline"} [variant] - `full` offers headings and lists, `inline` only text formatting (bold, italic, strikethrough, links).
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
  variant?: "full" | "inline";
}

/**
 * Sets the value of the hidden form field and fires an `input` event, so the form's
 * `onChange` handlers see the new value just like with a normal input.
 */
function setFieldValue(input: HTMLInputElement | null, value: string) {
  if (!input || input.value === value) return;
  Object.getOwnPropertyDescriptor(
    HTMLInputElement.prototype,
    "value",
  )?.set?.call(input, value);
  input.dispatchEvent(new Event("input", { bubbles: true }));
}

/**
 * An editor for markdown with two modes: the markdown itself (the default) and formatted text
 * ("what you see is what you get"). The toolbar switches between them.
 *
 * The formatted mode looks the same as where the text is shown (it shares `markdownClassName`
 * with the `Markdown` component) and reads and writes markdown with remark, the parser
 * `react-markdown` uses, so it interprets the text exactly like the page that shows it.
 * The character counter counts the markdown, as that is what is stored; switching to the
 * markdown mode shows which characters the formatting takes.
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
  variant = "full",
}: MarkdownEditorProps) {
  const nodes = variant === "full" ? FULL_NODES : INLINE_NODES;
  const [markdown, setMarkdown] = useState(defaultValue ?? "");
  // Starts with the markdown itself; the toolbar turns on the formatted mode.
  const [sourceMode, setSourceMode] = useState(true);
  const [initialDoc] = useState(() => markdownToDoc(defaultValue ?? "", nodes));
  const hiddenInputRef = useRef<HTMLInputElement>(null);
  const textareaRef = useRef<HTMLTextAreaElement>(null);
  const onChangeRef = useRef(onChange);
  onChangeRef.current = onChange;

  const update = (value: string) => {
    setMarkdown(value);
    setFieldValue(hiddenInputRef.current, value);
    onChangeRef.current?.(value);
  };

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
        ...(variant === "inline"
          ? {
              heading: false,
              bulletList: false,
              orderedList: false,
              listItem: false,
              listKeymap: false,
              blockquote: false,
              codeBlock: false,
              horizontalRule: false,
            }
          : {}),
      }),
      Placeholder.configure({ placeholder: placeholder ?? "" }),
      SoftBreak,
      RawMarkdownBlock,
      RawMarkdownInline,
    ],
    content: initialDoc,
    editorProps: {
      attributes: {
        class: cn(
          markdownClassName,
          "markdown-editor-content min-h-full p-3 outline-none",
        ),
        ...(label ? { "aria-label": label } : {}),
      },
    },
    onUpdate: ({ editor }) => update(docToMarkdown(editor.getJSON())),
  });

  useEffect(() => {
    editor?.setEditable(!disabled);
  }, [editor, disabled]);

  const toggleSourceMode = () => {
    // The markdown typed in the source mode becomes the content of the formatted mode.
    if (sourceMode)
      editor?.commands.setContent(markdownToDoc(markdown, nodes), {
        emitUpdate: false,
      });
    setSourceMode(!sourceMode);
  };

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
          "markdown-editor relative rounded-md border border-gray-200 overflow-hidden transition-all focus-within:ring-2",
          tooLong && "border-red-400",
          disabled && "bg-gray-100 cursor-not-allowed text-gray-500",
        )}
      >
        <MarkdownToolbar
          editor={editor}
          disabled={disabled}
          variant={variant}
          sourceMode={sourceMode}
          onToggleSourceMode={toggleSourceMode}
        />

        {/* One resizable area for both modes, so its size stays the same when switching. */}
        <div
          className={cn(
            "min-h-20 resize-y overflow-auto",
            variant === "full" ? "h-48" : "h-24",
          )}
        >
          {sourceMode ? (
            <textarea
              ref={textareaRef}
              value={markdown}
              onChange={(e) => update(e.target.value)}
              disabled={disabled}
              placeholder={placeholder}
              aria-label={label}
              className="block h-full w-full resize-none bg-transparent p-3 font-mono text-sm leading-snug outline-none placeholder:text-gray-400"
            />
          ) : editor ? (
            <EditorContent editor={editor} className="h-full" />
          ) : (
            <div className="h-full p-3 text-sm text-gray-400 animate-pulse">
              {t("loading")}
            </div>
          )}
        </div>

        {name && (
          // Visually hidden but still focusable by the browser, so native `required`
          // and custom validity messages show up when the form is submitted.
          <input
            ref={hiddenInputRef}
            type="text"
            name={name}
            defaultValue={defaultValue ?? ""}
            required={required}
            onFocus={() =>
              sourceMode
                ? textareaRef.current?.focus()
                : editor?.commands.focus()
            }
            tabIndex={-1}
            aria-hidden="true"
            className="absolute bottom-0 left-1/2 h-px w-px opacity-0 pointer-events-none"
          />
        )}
      </div>

      <style>
        {`
          /* The same toolbar overrides as the HtmlEditor's, so both toolbars look alike. */
          .markdown-editor .ql-toolbar.ql-snow {
            border: none;
            border-bottom: 1px solid #e5e7eb;
            background-color: #f9fafb;
          }
          .markdown-editor .ql-toolbar .ql-formats svg {
            width: 18px;
            height: 18px;
          }
          .markdown-editor-content p.is-editor-empty:first-child::before {
            content: attr(data-placeholder);
            /* Same as the placeholder of the markdown mode (font-mono, text-gray-400). */
            font-family: var(--font-mono);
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
