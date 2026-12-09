import ReactMarkdown from "react-markdown";
import remarkGfm from "remark-gfm";

/**
 * Props for the Markdown component.
 * @interface MarkdownProps
 * @property {string} children - The raw markdown string to be parsed and rendered.
 */
interface MarkdownProps {
  children: string;
}

/**
 * The styling of rendered markdown. Shared with the MarkdownEditor, so text looks the same
 * while it is being edited as where it is shown.
 */
export const markdownClassName = [
  "prose prose-sm max-w-none leading-snug",
  "prose-p:!my-0 [&_p+p]:!mt-[1.375em]",
  "prose-ul:!my-0.5 prose-ol:!my-0.5 prose-li:!my-0 [&_li>p]:!my-0",
  "[&_ul]:list-disc [&_ul]:ml-6",
  "[&_h1]:text-2xl [&_h1]:font-bold [&_h1]:mb-4",
  "[&_a]:text-(--board-primary) [&_a:hover]:text-(--board-primary-dark) [&_a]:font-semibold [&_a]:underline [&_a]:underline-offset-4",
].join(" ");

/**
 * A stylized wrapper for rendering Markdown content with GitHub Flavored Markdown (GFM) support.
 *
 * This component uses `react-markdown` to transform markdown strings into safe HTML.
 * The styling comes from `markdownClassName`, which the MarkdownEditor uses as well.
 *
 * Key Features:
 * - **GFM Support**: Enables tables, task lists, and strikethroughs via `remark-gfm`.
 * - **Safe Links**: Automatically adds `target="_blank"` and `rel="noreferrer"` to all anchors.
 *
 * @component
 * @param {MarkdownProps} props - The component properties.
 */
export default function Markdown({ children }: MarkdownProps) {
  return (
    <div className={markdownClassName}>
      <ReactMarkdown
        remarkPlugins={[remarkGfm]}
        components={{
          a: ({ node, ...props }) => (
            <a target="_blank" rel="noreferrer" {...props} />
          ),
        }}
      >
        {children}
      </ReactMarkdown>
    </div>
  );
}
