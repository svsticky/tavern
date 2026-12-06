import type { ReactNode } from "react";
import { cn } from "~/util/tailwind.util";
import Button from "../Button";

/**
 * Props for the ToolbarButton component.
 * @interface ToolbarButtonProps
 * @property {string} title - Tooltip and accessible name of the button.
 * @property {boolean} [active] - Whether the formatting of this button applies to the current selection.
 * @property {boolean} [disabled] - Whether the button can be clicked.
 * @property {() => void} onClick - Called when the button is clicked.
 * @property {ReactNode} children - The icon shown in the button.
 */
interface ToolbarButtonProps {
  title: string;
  active?: boolean;
  disabled?: boolean;
  onClick: () => void;
  children: ReactNode;
}

/**
 * A single icon button in the MarkdownEditor toolbar: the app's `Button`, made compact and icon-only.
 * Mouse down is prevented so clicking the toolbar keeps the editor's current selection.
 *
 * @component
 * @param {ToolbarButtonProps} props - The component properties.
 */
export default function ToolbarButton({
  title,
  active = false,
  disabled = false,
  onClick,
  children,
}: ToolbarButtonProps) {
  return (
    <Button
      type="button"
      variant="secondary"
      title={title}
      aria-label={title}
      aria-pressed={active}
      disabled={disabled}
      onMouseDown={(e) => e.preventDefault()}
      onClick={onClick}
      className={cn(
        "p-1.5 rounded border-0 bg-transparent font-normal text-gray-600 hover:bg-gray-200 hover:text-gray-900",
        active && "bg-gray-200 text-(--board-primary)",
      )}
    >
      {children}
    </Button>
  );
}
