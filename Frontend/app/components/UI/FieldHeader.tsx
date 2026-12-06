import { cn } from "~/util/tailwind.util";
import RequiredAsterisk from "./RequiredAstrix";

/**
 * Props for the FieldHeader component.
 * @property {string | null} [label] - The label text shown above the field.
 * @property {boolean} [required] - Whether to show the required asterisk.
 * @property {number} [maxLength] - When set, shows a `count / maxLength` character counter.
 * @property {number} [charCount] - The current number of characters in the field.
 */
interface FieldHeaderProps {
  label?: string | null;
  required?: boolean;
  maxLength?: number;
  charCount?: number;
}

/**
 * The shared header of form fields: the label with its required asterisk on the left and,
 * when the field has a maximum length, a character counter on the right. Used by `Input`,
 * `TextArea` and `MarkdownEditor` so every field shows its label and counter the same way.
 * The counter turns red once the count exceeds the maximum (only possible in fields that
 * cannot enforce `maxLength` natively, such as the markdown editor).
 *
 * @component
 * @param {FieldHeaderProps} props - The component properties.
 */
export default function FieldHeader({
  label,
  required = false,
  maxLength,
  charCount = 0,
}: FieldHeaderProps) {
  if (!label && maxLength === undefined) return null;

  const tooLong = maxLength !== undefined && charCount > maxLength;

  return (
    <div className="flex justify-between items-center">
      <div className="flex">
        {label && (
          <span className="text-sm font-medium text-gray-700">{label}</span>
        )}
        <RequiredAsterisk required={required} />
      </div>
      {maxLength !== undefined && (
        <span
          data-testid="char-counter"
          className={cn(
            "text-xs",
            tooLong ? "text-red-600 font-semibold" : "text-gray-500",
          )}
        >
          {charCount} / {maxLength}
        </span>
      )}
    </div>
  );
}
