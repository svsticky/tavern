import type { ReactNode } from "react";

/*
 * The toolbar icons of Quill (BSD-3-Clause, https://github.com/slab/quill/tree/main/packages/quill/src/assets/icons),
 * the editor of the HtmlEditor. They use Quill's own classes, so `quill.snow.css` gives them the
 * same colors as in the HtmlEditor's toolbar (including hover and active).
 */

function Icon({ children }: { children: ReactNode }) {
  return (
    <svg viewBox="0 0 18 18" aria-hidden="true">
      {children}
    </svg>
  );
}

export const BoldIcon = () => (
  <Icon>
    <path
      className="ql-stroke"
      d="M5,4H9.5A2.5,2.5,0,0,1,12,6.5v0A2.5,2.5,0,0,1,9.5,9H5A0,0,0,0,1,5,9V4A0,0,0,0,1,5,4Z"
    />
    <path
      className="ql-stroke"
      d="M5,9h5.5A2.5,2.5,0,0,1,13,11.5v0A2.5,2.5,0,0,1,10.5,14H5a0,0,0,0,1,0,0V9A0,0,0,0,1,5,9Z"
    />
  </Icon>
);

export const ItalicIcon = () => (
  <Icon>
    <line className="ql-stroke" x1="7" x2="13" y1="4" y2="4" />
    <line className="ql-stroke" x1="5" x2="11" y1="14" y2="14" />
    <line className="ql-stroke" x1="8" x2="10" y1="14" y2="4" />
  </Icon>
);

export const StrikeIcon = () => (
  <Icon>
    <line className="ql-stroke ql-thin" x1="15.5" x2="2.5" y1="8.5" y2="9.5" />
    <path
      className="ql-fill"
      d="M9.007,8C6.542,7.791,6,7.519,6,6.5,6,5.792,7.283,5,9,5c1.571,0,2.765.679,2.969,1.309a1,1,0,0,0,1.9-.617C13.356,4.106,11.354,3,9,3,6.2,3,4,4.538,4,6.5a3.2,3.2,0,0,0,.5,1.843Z"
    />
    <path
      className="ql-fill"
      d="M8.984,10C11.457,10.208,12,10.479,12,11.5c0,0.708-1.283,1.5-3,1.5-1.571,0-2.765-.679-2.969-1.309a1,1,0,1,0-1.9.617C4.644,13.894,6.646,15,9,15c2.8,0,5-1.538,5-3.5a3.2,3.2,0,0,0-.5-1.843Z"
    />
  </Icon>
);

export const ListOrderedIcon = () => (
  <Icon>
    <line className="ql-stroke" x1="7" x2="15" y1="4" y2="4" />
    <line className="ql-stroke" x1="7" x2="15" y1="9" y2="9" />
    <line className="ql-stroke" x1="7" x2="15" y1="14" y2="14" />
    <line className="ql-stroke ql-thin" x1="2.5" x2="4.5" y1="5.5" y2="5.5" />
    <path
      className="ql-fill"
      d="M3.5,6A0.5,0.5,0,0,1,3,5.5V3.085l-0.276.138A0.5,0.5,0,0,1,2.053,3c-0.124-.247-0.023-0.324.224-0.447l1-.5A0.5,0.5,0,0,1,4,2.5v3A0.5,0.5,0,0,1,3.5,6Z"
    />
    <path
      className="ql-stroke ql-thin"
      d="M4.5,10.5h-2c0-.234,1.85-1.076,1.85-2.234A0.959,0.959,0,0,0,2.5,8.156"
    />
    <path
      className="ql-stroke ql-thin"
      d="M2.5,14.846a0.959,0.959,0,0,0,1.85-.109A0.7,0.7,0,0,0,3.75,14a0.688,0.688,0,0,0,.6-0.736,0.959,0.959,0,0,0-1.85-.109"
    />
  </Icon>
);

export const ListBulletIcon = () => (
  <Icon>
    <line className="ql-stroke" x1="6" x2="15" y1="4" y2="4" />
    <line className="ql-stroke" x1="6" x2="15" y1="9" y2="9" />
    <line className="ql-stroke" x1="6" x2="15" y1="14" y2="14" />
    <line className="ql-stroke" x1="3" x2="3" y1="4" y2="4" />
    <line className="ql-stroke" x1="3" x2="3" y1="9" y2="9" />
    <line className="ql-stroke" x1="3" x2="3" y1="14" y2="14" />
  </Icon>
);

export const LinkIcon = () => (
  <Icon>
    <line className="ql-stroke" x1="7" x2="11" y1="7" y2="11" />
    <path
      className="ql-even ql-stroke"
      d="M8.9,4.577a3.476,3.476,0,0,1,.36,4.679A3.476,3.476,0,0,1,4.577,8.9C3.185,7.5,2.035,6.4,4.217,4.217S7.5,3.185,8.9,4.577Z"
    />
    <path
      className="ql-even ql-stroke"
      d="M13.423,9.1a3.476,3.476,0,0,0-4.679-.36,3.476,3.476,0,0,0,.36,4.679c1.392,1.392,2.5,2.542,4.679.36S14.815,10.5,13.423,9.1Z"
    />
  </Icon>
);

export const CleanIcon = () => (
  <Icon>
    <line className="ql-stroke" x1="5" x2="13" y1="3" y2="3" />
    <line className="ql-stroke" x1="6" x2="9.35" y1="12" y2="3" />
    <line className="ql-stroke" x1="11" x2="15" y1="11" y2="15" />
    <line className="ql-stroke" x1="15" x2="11" y1="11" y2="15" />
    <rect
      className="ql-fill"
      height="1"
      rx="0.5"
      ry="0.5"
      width="7"
      x="2"
      y="14"
    />
  </Icon>
);

/** The arrow of Quill's dropdown pickers, such as the heading picker. */
export const DropdownIcon = () => (
  <Icon>
    <polygon className="ql-stroke" points="7 11 9 13 11 11 7 11" />
    <polygon className="ql-stroke" points="7 7 9 5 11 7 7 7" />
  </Icon>
);

/** Not part of Quill: an eye in Quill's style, for turning the formatted (WYSIWYG) mode on. */
export const EyeIcon = () => (
  <Icon>
    <path
      className="ql-stroke"
      d="M1.5,9C3.5,5.5,6,4,9,4s5.5,1.5,7.5,5C14.5,12.5,12,14,9,14S3.5,12.5,1.5,9Z"
    />
    <circle className="ql-stroke" cx="9" cy="9" r="2.5" />
  </Icon>
);
