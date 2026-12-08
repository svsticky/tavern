import { t } from "i18next";
import { PencilIcon, PlusIcon, TrashIcon } from "lucide-react";
import type React from "react";
import { useCallback, useEffect, useState } from "react";
import toast from "react-hot-toast";
import { useNavigate } from "react-router";
import {
  type ConnectorResponseDto,
  deleteConnectorsMemberConnectionsById,
  getConnectors,
  getConnectorsEligibleByMemberId,
  getConnectorsMemberConnections,
  type MemberConnectorConnectionResponseDto,
} from "~/api";
import BorderedTile from "~/components/Tiles/BorderedTile";
import DataTableTile, { type Column } from "~/components/Tiles/DataTableTile";
import Button from "~/components/UI/Button";
import { useConfirm } from "~/components/UI/ConfirmModal/useConfirm";
import Input from "~/components/UI/Input";
import Modal from "~/components/UI/Modal/Modal";
import Select from "~/components/UI/Select";
import { appendErrorMessage } from "~/util/error.util";
import MemberConnectionOverlay from "./MemberConnectionOverlay";

interface MemberConnectionsPanelProps {
  /** When set, scopes the panel to a single member (used in Edit Member's Connectors tab). */
  member?: { id: string; name: string; email?: string };
  /** Optional preloaded connectors list. */
  connectors?: ConnectorResponseDto[];
  /** Callback invoked after changes so parent counts stay fresh. */
  onChanged?: () => void;
}

/**
 * Reusable management table for viewing, adding, editing, and removing member connector overrides/connections
 * — used both globally on Admin Connectors and per-member on Edit Member.
 */
export default function MemberConnectionsPanel({
  member,
  connectors: providedConnectors,
  onChanged,
}: MemberConnectionsPanelProps) {
  const navigate = useNavigate();
  const [confirmModal, confirm] = useConfirm();
  const [loading, setLoading] = useState(true);
  const [connections, setConnections] = useState<
    MemberConnectorConnectionResponseDto[]
  >([]);
  const [connectors, setConnectors] = useState<ConnectorResponseDto[]>(
    providedConnectors ?? [],
  );
  const [connectorFilter, setConnectorFilter] = useState<string>("");
  const [searchQuery, setSearchQuery] = useState("");
  const [modalOpen, setModalOpen] = useState(false);
  const [editingConnection, setEditingConnection] = useState<
    MemberConnectorConnectionResponseDto | undefined
  >(undefined);

  useEffect(() => {
    if (providedConnectors) {
      setConnectors(providedConnectors);
    }
  }, [providedConnectors]);

  const loadData = useCallback(async () => {
    setLoading(true);
    try {
      const [connRes, connectorsRes] = await Promise.all([
        getConnectorsMemberConnections({
          query: member ? { memberId: member.id } : undefined,
        }),
        providedConnectors
          ? Promise.resolve(null)
          : member
            ? getConnectorsEligibleByMemberId({
                path: { memberId: member.id },
              })
            : getConnectors(),
      ]);

      if (connRes.data) {
        setConnections(connRes.data);
      }
      if (connectorsRes?.data) {
        setConnectors(connectorsRes.data);
      }
    } catch (err) {
      console.error("Failed loading member connector connections:", err);
      toast.error(appendErrorMessage(t("failed_fetching"), err));
    } finally {
      setLoading(false);
    }
  }, [member, providedConnectors]);

  useEffect(() => {
    loadData();
  }, [loadData]);

  const handleDelete = async (
    connection: MemberConnectorConnectionResponseDto,
  ) => {
    if (!(await confirm(t("member_connection_delete_confirm")))) return;

    try {
      const res = await deleteConnectorsMemberConnectionsById({
        path: { id: connection.id },
      });
      if (res.error) throw res.error;
      toast.success(t("member_connection_deleted"));
      await loadData();
      onChanged?.();
    } catch (err) {
      console.error("Failed deleting member connection:", err);
      toast.error(
        appendErrorMessage(t("member_connection_delete_failed"), err),
      );
    }
  };

  const filteredConnections = connections.filter((c) => {
    if (connectorFilter && String(c.connectorId) !== connectorFilter) {
      return false;
    }
    if (searchQuery.trim()) {
      const q = searchQuery.toLowerCase();
      return (
        c.memberName.toLowerCase().includes(q) ||
        c.memberEmail.toLowerCase().includes(q) ||
        c.connectorName.toLowerCase().includes(q) ||
        (c.externalIdentifier?.toLowerCase().includes(q) ?? false) ||
        (c.externalAccountId?.toLowerCase().includes(q) ?? false)
      );
    }
    return true;
  });

  const availableConnectorsForMember = member
    ? connectors.filter(
        (c) =>
          c.enabled && !connections.some((conn) => conn.connectorId === c.id),
      )
    : connectors.filter((c) => c.enabled && c.groupConnectionCount > 0);

  const columns: Column<MemberConnectorConnectionResponseDto>[] = [
    ...(!member
      ? [
          {
            header: t("member"),
            render: (item: MemberConnectorConnectionResponseDto) => (
              <div className="flex flex-col">
                <button
                  type="button"
                  className="font-medium text-(--board-primary) hover:underline cursor-pointer text-left"
                  onClick={(e) => {
                    e.stopPropagation();
                    navigate(`/admin/members/${item.memberId}`);
                  }}
                >
                  {item.memberName}
                </button>
                <span className="text-xs text-slate-500">
                  {item.memberEmail}
                </span>
              </div>
            ),
          },
        ]
      : []),
    {
      header: t("connector"),
      render: (item) => (
        <div className="flex items-center gap-2">
          <span className="font-medium text-slate-800">
            {item.connectorName}
          </span>
          <span
            className={`text-xs px-2 py-0.5 rounded-full font-medium ${
              item.connectorEnabled
                ? "bg-green-100 text-green-700"
                : "bg-slate-100 text-slate-500"
            }`}
          >
            {item.connectorEnabled ? t("enabled") : t("disabled")}
          </span>
        </div>
      ),
    },
    {
      header: t("connector_external_member_identifier"),
      render: (item) =>
        item.externalIdentifier ? (
          <span className="font-mono text-xs text-slate-700">
            {item.externalIdentifier}
          </span>
        ) : (
          <span className="text-xs text-slate-400 italic">
            {t("connector_uses_primary_email")}
          </span>
        ),
    },
    {
      header: t("connector_external_account_id"),
      render: (item) =>
        item.externalAccountId ? (
          <span className="font-mono text-xs text-slate-700">
            {item.externalAccountId}
          </span>
        ) : (
          <span className="text-xs text-slate-400">—</span>
        ),
    },
    {
      header: "",
      className: "text-right",
      render: (item) => (
        <div className="flex items-center justify-end gap-2">
          <Button
            type="button"
            variant="secondary"
            className="px-2.5 py-1.5 text-xs"
            onClick={(e) => {
              e.stopPropagation();
              setEditingConnection(item);
              setModalOpen(true);
            }}
            aria-label={t("edit")}
          >
            <PencilIcon className="w-3.5 h-3.5" />
          </Button>
          <Button
            type="button"
            variant="danger"
            className="px-2.5 py-1.5 text-xs"
            onClick={(e) => {
              e.stopPropagation();
              handleDelete(item);
            }}
            aria-label={t("remove")}
          >
            <TrashIcon className="w-3.5 h-3.5" />
          </Button>
        </div>
      ),
    },
  ];

  return (
    <div className="space-y-4">
      <div className="flex flex-col sm:flex-row sm:items-end justify-between gap-3">
        <div className="flex flex-col sm:flex-row gap-3 flex-1">
          {!member && (
            <div className="sm:w-64">
              <Input
                label={t("search")}
                placeholder={t("connector_search_members_placeholder")}
                value={searchQuery}
                onChange={(e: React.ChangeEvent<HTMLInputElement>) =>
                  setSearchQuery(e.target.value)
                }
              />
            </div>
          )}
          {connectors.length > 1 && (
            <div className="sm:w-56">
              <Select
                label={t("connector")}
                value={connectorFilter}
                onChange={(e: React.ChangeEvent<HTMLSelectElement>) =>
                  setConnectorFilter(e.target.value)
                }
                options={[
                  { value: "", label: t("all_connectors") },
                  ...connectors.map((c) => ({ value: c.id, label: c.name })),
                ]}
              />
            </div>
          )}
        </div>

        <Button
          type="button"
          onClick={() => {
            setEditingConnection(undefined);
            setModalOpen(true);
          }}
          disabled={availableConnectorsForMember.length === 0}
        >
          <PlusIcon className="w-4 h-4" />
          {t("add_member_connection")}
        </Button>
      </div>

      {connectors.length === 0 && !loading && (
        <p className="text-sm text-slate-500 italic">
          {t("no_connectors_configured_hint")}
        </p>
      )}

      <BorderedTile>
        <DataTableTile
          data={loading ? [] : filteredConnections}
          columns={columns}
          emptyText={loading ? t("loading") : t("no_member_connections")}
        />
      </BorderedTile>

      <Modal
        isOpen={modalOpen}
        onClose={() => {
          setModalOpen(false);
          setEditingConnection(undefined);
        }}
        title={
          editingConnection
            ? t("edit_member_connection")
            : t("add_member_connection")
        }
      >
        <MemberConnectionOverlay
          connection={editingConnection}
          connectors={
            editingConnection ? connectors : availableConnectorsForMember
          }
          lockedMember={member}
          onSuccess={() => {
            setModalOpen(false);
            setEditingConnection(undefined);
            loadData();
            onChanged?.();
          }}
        />
      </Modal>

      {confirmModal}
    </div>
  );
}
