import { describe, expect, it } from "vitest";
import FieldHeader from "~/components/UI/FieldHeader";
import { render, screen } from "~/testUtils";

describe("FieldHeader", () => {
  it("renders nothing without a label or maximum length", () => {
    const { container } = render(<FieldHeader />);
    expect(container).toBeEmptyDOMElement();
  });

  it("renders the label with a required asterisk", () => {
    render(<FieldHeader label="Name" required />);
    expect(screen.getByText("Name")).toBeInTheDocument();
    expect(screen.getByText("*")).toBeInTheDocument();
  });

  it("shows the character counter when a maximum length is given", () => {
    render(<FieldHeader label="Name" maxLength={10} charCount={4} />);
    const counter = screen.getByTestId("char-counter");
    expect(counter).toHaveTextContent("4 / 10");
    expect(counter).toHaveClass("text-gray-500");
  });

  it("highlights the counter once the maximum is exceeded", () => {
    render(<FieldHeader maxLength={10} charCount={11} />);
    expect(screen.getByTestId("char-counter")).toHaveClass("text-red-600");
  });
});
