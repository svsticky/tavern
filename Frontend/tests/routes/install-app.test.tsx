import { act, fireEvent, render, screen } from "@testing-library/react";
import { MemoryRouter } from "react-router";
import { beforeEach, describe, expect, it, vi } from "vitest";
import InstallApp from "~/routes/install-app";
import { isRunningAsApp } from "~/util/app-mode";

vi.mock("@khmyznikov/pwa-install", () => ({}));
vi.mock("~/util/app-mode", () => ({ isRunningAsApp: vi.fn() }));

type DialogElement = HTMLElement & {
  showDialog?: (forced?: boolean) => void;
  styles?: Record<string, string>;
};

const renderPage = async () => {
  render(
    <MemoryRouter>
      <InstallApp />
    </MemoryRouter>,
  );
  // Let the dynamic import of the install dialog finish.
  await act(async () => {});
  return document.querySelector("pwa-install") as DialogElement | null;
};

describe("InstallApp", () => {
  beforeEach(() => {
    vi.mocked(isRunningAsApp).mockReturnValue(false);
  });

  it("opens the install dialog from the install button", async () => {
    const dialog = await renderPage();
    if (!dialog) throw new Error("No install dialog rendered");
    dialog.showDialog = vi.fn();

    fireEvent.click(screen.getByRole("button", { name: "install_app_button" }));

    expect(dialog.showDialog).toHaveBeenCalledWith(true);
    expect(dialog.getAttribute("manifest-url")).toBe("/manifest.webmanifest");
    expect(dialog.styles).toEqual({ "--tint-color": "var(--board-primary)" });
  });

  it("says the app is installed once the dialog installed it", async () => {
    const dialog = await renderPage();

    act(() => {
      dialog?.dispatchEvent(new Event("pwa-install-success-event"));
    });

    expect(screen.getByText("install_app_installed")).toBeInTheDocument();
    expect(
      screen.getByRole("link", { name: "install_app_open" }),
    ).toBeInTheDocument();
  });

  it("says Koala already runs as an app when opened from the app", async () => {
    vi.mocked(isRunningAsApp).mockReturnValue(true);
    const dialog = await renderPage();

    expect(screen.getByText("install_app_running")).toBeInTheDocument();
    expect(dialog).toBeNull();
  });
});
