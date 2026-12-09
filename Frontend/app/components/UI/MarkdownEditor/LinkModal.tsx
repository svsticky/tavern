import { t } from "i18next";
import { useState } from "react";
import Button from "../Button";
import Input from "../Input";
import Modal from "../Modal/Modal";

/**
 * Props for the LinkModal component.
 * @interface LinkModalProps
 * @property {string} text - The initial link text.
 * @property {string} href - The initial URL; when set, the link exists and can be removed.
 * @property {(text: string, url: string) => void} onSave - Called with the entered text and URL.
 * @property {() => void} onRemove - Called when the existing link is removed.
 * @property {() => void} onClose - Called when the modal is closed without changes.
 */
interface LinkModalProps {
  text: string;
  href: string;
  onSave: (text: string, url: string) => void;
  onRemove: () => void;
  onClose: () => void;
}

/**
 * The modal of the MarkdownEditor in which a link is added or edited: it asks for the text
 * and the URL of the link. Render it only while it is open, so it starts with fresh values.
 *
 * @component
 * @param {LinkModalProps} props - The component properties.
 */
export default function LinkModal({
  text: initialText,
  href,
  onSave,
  onRemove,
  onClose,
}: LinkModalProps) {
  const [text, setText] = useState(initialText);
  const [url, setUrl] = useState(href);

  return (
    <Modal isOpen onClose={onClose} title={t(href ? "edit_link" : "add_link")}>
      <form
        className="flex flex-col gap-4"
        onSubmit={(e) => {
          e.preventDefault();
          // The modal is rendered in a portal, but React still bubbles the event to the
          // form the editor is in; that form must not be submitted.
          e.stopPropagation();
          onSave(text, url);
        }}
      >
        <Input
          label={t("text")}
          value={text}
          onChange={(e: React.ChangeEvent<HTMLInputElement>) =>
            setText(e.target.value)
          }
          placeholder={url}
        />
        <Input
          label={t("url")}
          value={url}
          onChange={(e: React.ChangeEvent<HTMLInputElement>) =>
            setUrl(e.target.value)
          }
          placeholder="https://"
          required
          autoFocus
        />
        <div className="flex flex-wrap justify-end gap-2">
          {href && (
            <Button
              type="button"
              variant="danger"
              onClick={onRemove}
              className="mr-auto"
            >
              {t("remove_link")}
            </Button>
          )}
          <Button type="button" variant="secondary" onClick={onClose}>
            {t("cancel")}
          </Button>
          <Button type="submit">{t("save")}</Button>
        </div>
      </form>
    </Modal>
  );
}
