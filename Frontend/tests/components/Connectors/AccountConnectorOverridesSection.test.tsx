import { fireEvent, screen, waitFor } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { renderWithProviders } from "~/testUtils";

const {
  getConnectorsMemberConfigurable,
  getConnectorsMemberConnections,
  postConnectorsMemberConnections,
  putConnectorsMemberConnectionsById,
  deleteConnectorsMemberConnectionsById,
} = vi.hoisted(() => ({
  getConnectorsMemberConfigurable: vi.fn(),
  getConnectorsMemberConnections: vi.fn(),
  postConnectorsMemberConnections: vi.fn(),
  putConnectorsMemberConnectionsById: vi.fn(),
  deleteConnectorsMemberConnectionsById: vi.fn(),
}));

vi.mock("~/api", () => ({
  getConnectorsMemberConfigurable,
  getConnectorsMemberConnections,
  postConnectorsMemberConnections,
  putConnectorsMemberConnectionsById,
  deleteConnectorsMemberConnectionsById,
}));

vi.mock("react-hot-toast", () => ({
  default: { success: vi.fn(), error: vi.fn() },
}));

import toast from "react-hot-toast";
import AccountConnectorOverridesSection from "~/components/Connectors/AccountConnectorOverridesSection";

describe("AccountConnectorOverridesSection", () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it("renders nothing when no configurable connectors exist", async () => {
    getConnectorsMemberConfigurable.mockResolvedValue({ data: [] });

    const { container } = renderWithProviders(
      <AccountConnectorOverridesSection
        memberId="m-1"
        primaryEmail="member@example.org"
      />,
    );

    await waitFor(() =>
      expect(getConnectorsMemberConfigurable).toHaveBeenCalled(),
    );
    expect(container).toBeEmptyDOMElement();
  });

  it("creates and clears a per-connector override for the member", async () => {
    getConnectorsMemberConfigurable.mockResolvedValue({
      data: [{ id: 1, name: "Google Workspace", type: "GoogleWorkspace" }],
    });
    getConnectorsMemberConnections.mockResolvedValueOnce({ data: [] });
    postConnectorsMemberConnections.mockResolvedValue({ data: { id: 10 } });

    renderWithProviders(
      <AccountConnectorOverridesSection
        memberId="m-1"
        primaryEmail="member@example.org"
      />,
    );

    const input = await screen.findByLabelText(/Google Workspace/i);
    fireEvent.change(input, { target: { value: "custom@example.org" } });

    getConnectorsMemberConnections.mockResolvedValueOnce({
      data: [
        {
          id: 10,
          memberId: "m-1",
          connectorId: 1,
          externalIdentifier: "custom@example.org",
        },
      ],
    });

    fireEvent.click(screen.getByRole("button", { name: /^save$/i }));

    await waitFor(() => {
      expect(postConnectorsMemberConnections).toHaveBeenCalledWith({
        body: {
          memberId: "m-1",
          connectorId: 1,
          externalIdentifier: "custom@example.org",
        },
      });
      expect(toast.success).toHaveBeenCalledWith("member_connection_created");
    });

    // Clearing the value deletes the override
    deleteConnectorsMemberConnectionsById.mockResolvedValue({});
    getConnectorsMemberConnections.mockResolvedValueOnce({ data: [] });

    fireEvent.change(input, { target: { value: "" } });
    fireEvent.click(screen.getByRole("button", { name: /^save$/i }));

    await waitFor(() => {
      expect(deleteConnectorsMemberConnectionsById).toHaveBeenCalledWith({
        path: { id: 10 },
      });
      expect(toast.success).toHaveBeenCalledWith("member_connection_deleted");
    });
  });
});
