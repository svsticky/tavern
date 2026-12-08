import { fireEvent, screen, waitFor } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { renderWithProviders } from "~/testUtils";

const {
  getConnectors,
  getConnectorsTypes,
  postConnectors,
  putConnectorsById,
  deleteConnectorsById,
  postConnectorsByIdSync,
  getConnectorsGroupConnections,
  getConnectorsMemberConnections,
  getGroups,
} = vi.hoisted(() => ({
  getConnectors: vi.fn(),
  getConnectorsTypes: vi.fn(),
  postConnectors: vi.fn(),
  putConnectorsById: vi.fn(),
  deleteConnectorsById: vi.fn(),
  postConnectorsByIdSync: vi.fn(),
  getConnectorsGroupConnections: vi.fn(),
  getConnectorsMemberConnections: vi.fn(),
  getGroups: vi.fn(),
}));

vi.mock("~/api", () => ({
  getConnectors,
  getConnectorsTypes,
  postConnectors,
  putConnectorsById,
  deleteConnectorsById,
  postConnectorsByIdSync,
  getConnectorsGroupConnections,
  getConnectorsMemberConnections,
  getGroups,
}));

vi.mock("react-hot-toast", () => ({
  default: { success: vi.fn(), error: vi.fn() },
}));

import toast from "react-hot-toast";
import ConnectorsPage from "~/routes/admin/connectors/connectors";

describe("ConnectorsPage", () => {
  const sampleConnector = {
    id: 1,
    name: "Sticky Google Workspace",
    type: "GoogleWorkspace" as const,
    displayName: "Google Workspace",
    capabilities: ["GroupSync" as const],
    enabled: true,
    dryRun: true,
    allowMemberOverride: true,
    configurationJson: JSON.stringify({
      impersonatedAdminEmail: "admin@example.org",
    }),
    configuredSecrets: ["serviceAccountKeyJson"],
    groupConnectionCount: 2,
    memberConnectionCount: 1,
    createdAt: "2026-01-01T00:00:00Z",
    updatedAt: "2026-01-01T00:00:00Z",
  };

  beforeEach(() => {
    vi.clearAllMocks();
    getConnectors.mockResolvedValue({ data: [sampleConnector] });
    getConnectorsTypes.mockResolvedValue({
      data: [
        {
          type: "GoogleWorkspace",
          displayName: "Google Workspace",
          capabilities: ["GroupSync"],
        },
      ],
    });
    getConnectorsGroupConnections.mockResolvedValue({ data: [] });
    getConnectorsMemberConnections.mockResolvedValue({ data: [] });
    getGroups.mockResolvedValue({ data: [] });
  });

  it("renders configured connectors and triggers manual sync", async () => {
    postConnectorsByIdSync.mockResolvedValue({ data: {} });

    renderWithProviders(<ConnectorsPage />, { route: "/admin/connectors" });

    expect(
      await screen.findByText("Sticky Google Workspace"),
    ).toBeInTheDocument();
    expect(screen.getByText("enabled")).toBeInTheDocument();
    expect(screen.getByText("connector_dry_run")).toBeInTheDocument();

    fireEvent.click(screen.getByRole("button", { name: /sync_all/i }));

    await waitFor(() => {
      expect(postConnectorsByIdSync).toHaveBeenCalledWith({ path: { id: 1 } });
      expect(toast.success).toHaveBeenCalledWith("connector_sync_enqueued");
    });
  });

  it("switches between Connectors, Groups, and Members tabs", async () => {
    renderWithProviders(<ConnectorsPage />, { route: "/admin/connectors" });

    await screen.findByText("Sticky Google Workspace");

    fireEvent.click(
      screen.getByRole("tab", { name: /connectors_tab_groups/i }),
    );
    expect(await screen.findByText("no_group_connections")).toBeInTheDocument();

    fireEvent.click(
      screen.getByRole("tab", { name: /connectors_tab_members/i }),
    );
    expect(
      await screen.findByText("no_member_connections"),
    ).toBeInTheDocument();
  });

  it("hides Groups and Members tabs when no connectors are enabled or linked", async () => {
    getConnectors.mockResolvedValue({
      data: [
        {
          ...sampleConnector,
          enabled: false,
          groupConnectionCount: 0,
          memberConnectionCount: 0,
        },
      ],
    });

    renderWithProviders(<ConnectorsPage />, { route: "/admin/connectors" });

    await screen.findByText("Sticky Google Workspace");
    expect(
      screen.queryByRole("tab", { name: /connectors_tab_groups/i }),
    ).not.toBeInTheDocument();
    expect(
      screen.queryByRole("tab", { name: /connectors_tab_members/i }),
    ).not.toBeInTheDocument();
  });

  it("creates a new connector from the Add Connector modal", async () => {
    postConnectors.mockResolvedValue({ data: { id: 2 } });

    renderWithProviders(<ConnectorsPage />, { route: "/admin/connectors" });

    await screen.findByText("Sticky Google Workspace");
    fireEvent.click(screen.getByRole("button", { name: /add_connector/i }));

    const nameInput = screen.getByLabelText(/connector_name/i);
    fireEvent.change(nameInput, { target: { value: "Backup Google" } });

    fireEvent.click(screen.getByRole("button", { name: /^create$/i }));

    await waitFor(() => {
      expect(postConnectors).toHaveBeenCalledWith(
        expect.objectContaining({
          body: expect.objectContaining({
            name: "Backup Google",
            type: "GoogleWorkspace",
          }),
        }),
      );
      expect(toast.success).toHaveBeenCalledWith("connector_created");
    });
  });
});
