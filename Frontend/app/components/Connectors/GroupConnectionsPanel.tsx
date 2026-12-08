import { t } from "i18next";
import { PencilIcon, PlusIcon, RefreshCwIcon, TrashIcon } from "lucide-react";
import type React from "react";
import { useCallback, useEffect, useState } from "react";
import toast from "react-hot-toast";
import { useNavigate } from "react-router";
import {
  type ConnectorResponseDto,
  deleteConnectorsGroupConnectionsById,
  type GroupConnectorConnectionResponseDto,
  type GroupResponseDto,
  getConnectors,
  getConnectorsGroupConnections,
  getGroups,
  postConnectorsGroupConnectionsByIdSync,
} from "~/api";
import BorderedTile from "~/components/Tiles/BorderedTile";
import DataTableTile, { type Column } from "~/components/Tiles/DataTableTile";
import Button from "~/components/UI/Button";
import { useConfirm } from "~/components/UI/ConfirmModal/useConfirm";
import Input from "~/components/UI/Input";
import Modal from "~/components/UI/Modal/Modal";
import Select from "~/components/UI/Select";
import { appendErrorMessage } from "~/util/error.util";
import GroupConnectionOverlay from "./GroupConnectionOverlay";

interface GroupConnectionsPanelProps {
  /** When set, scopes the panel to a single group (used in Edit Group's Connectors tab). */
  groupId?: number;
  /** Optional preloaded connectors list to avoid duplicate requests when embedded in Admin Connectors page. */
  connectors?: ConnectorResponseDto[];
  /** Callback invoked after connections are created, updated, or deleted so parent counts stay fresh. */
  onChanged?: () => void;
}

/**
 * Reusable management table for viewing, adding, editing, deleting, and manually syncing
 * group connector connections — used both globally on Admin Connectors and per-group on Edit Group.
 */
export default function GroupConnectionsPanel({
  groupId,
  connectors: providedConnectors,
  onChanged,
}: GroupConnectionsPanelProps) {
  const navigate = useNavigate();
  const [confirmModal, confirm] = useConfirm();
  const [loading, setLoading] = useState(true);
  const [connections, setConnections] = useState<
    GroupConnectorConnectionResponseDto[]
  >([]);
  const [connectors, setConnectors] = useState<ConnectorResponseDto[]>(
    providedConnectors ?? [],
  );
  const [groups, setGroups] = useState<GroupResponseDto[]>([]);
  const [connectorFilter, setConnectorFilter] = useState<string>("");
  const [searchQuery, setSearchQuery] = useState("");
  const [syncingId, setSyncingId] = useState<number | null>(null);
  const [modalOpen, setModalOpen] = useState(false);
  const [editingConnection, setEditingConnection] = useState<
    GroupConnectorConnectionResponseDto | undefined
  >(undefined);

  useEffect(() => {
    if (providedConnectors) {
      setConnectors(providedConnectors);
    }
  }, [providedConnectors]);

  const loadData = useCallback(async () => {
    setLoading(true);
    try {
      const [connRes, connectorsRes, groupsRes] = await Promise.all([
        getConnectorsGroupConnections({
          query: groupId ? { groupId } : undefined,
        }),
        providedConnectors ? Promise.resolve(null) : getConnectors(),
        groupId
          ? Promise.resolve(null)
          : getGroups({ query: { IncludeInactive: true } }),
      ]);

      if (connRes.data) {
        setConnections(connRes.data);
      }
      if (connectorsRes?.data) {
        setConnectors(connectorsRes.data);
      }
      if (groupsRes?.data) {
        setGroups(groupsRes.data);
      }
    } catch (err) {
      console.error("Failed loading group connector connections:", err);
      toast.error(appendErrorMessage(t("failed_fetching"), err));
    } finally {
      setLoading(false);
    }
  }, [groupId, providedConnectors]);

  useEffect(() => {
    loadData();
  }, [loadData]);

  const handleSync = async (
    connection: GroupConnectorConnectionResponseDto,
  ) => {
    setSyncingId(connection.id);
    try {
      const res = await postConnectorsGroupConnectionsByIdSync({
        path: { id: connection.id },
      });
      if (res.error) throw res.error;
      toast.success(t("connector_sync_enqueued"));
    } catch (err) {
      console.error("Failed syncing group connection:", err);
      toast.error(appendErrorMessage(t("connector_sync_failed"), err));
    } finally {
      setSyncingId(null);
    }
  };

  const handleDelete = async (
    connection: GroupConnectorConnectionResponseDto,
  ) => {
    if (!(await confirm(t("group_connection_delete_confirm")))) return;

    try {
      const res = await deleteConnectorsGroupConnectionsById({
        path: { id: connection.id },
      });
      if (res.error) throw res.error;
      toast.success(t("group_connection_deleted"));
      await loadData();
      onChanged?.();
    } catch (err) {
      console.error("Failed deleting group connection:", err);
      toast.error(appendErrorMessage(t("group_connection_delete_failed"), err));
    }
  };

  const filteredConnections = connections.filter((c) => {
    if (connectorFilter && String(c.connectorId) !== connectorFilter) {
      return false;
    }
    if (searchQuery.trim()) {
      const q = searchQuery.toLowerCase();
      return (
        c.groupName.toLowerCase().includes(q) ||
        c.connectorName.toLowerCase().includes(q) ||
        c.externalIdentifier.toLowerCase().includes(q)
      );
    }
    return true;
  });

  const columns: Column<GroupConnectorConnectionResponseDto>[] = [
    ...(!groupId
      ? [
          {
            header: t("group"),
            render: (item: GroupConnectorConnectionResponseDto) => (
              <button
                type="button"
                className="font-medium text-(--board-primary) hover:underline cursor-pointer text-left"
                onClick={(e) => {
                  e.stopPropagation();
                  navigate(`/admin/groups/${item.groupId}`);
                }}
              >
                {item.groupName}
              </button>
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
      header: t("connector_external_group_identifier"),
      render: (item) => (
        <span className="font-mono text-xs text-slate-700">
          {item.externalIdentifier}
        </span>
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
            className="px-3 py-1.5 text-xs"
            disabled={!item.connectorEnabled || syncingId === item.id}
            onClick={(e) => {
              e.stopPropagation();
              handleSync(item);
            }}
          >
            <RefreshCwIcon
              className={`w-3.5 h-3.5 ${syncingId === item.id ? "animate-spin" : ""}`}
            />
            {t("sync")}
          </Button>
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

  const enabledConnectors = connectors.filter((c) => c.enabled);

  return (
    <div className="space-y-4">
      <div className="flex flex-col sm:flex-row sm:items-end justify-between gap-3">
        <div className="flex flex-col sm:flex-row gap-3 flex-1">
          {!groupId && (
            <div className="sm:w-64">
              <Input
                label={t("search")}
                placeholder={t("connector_search_groups_placeholder")}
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
          disabled={enabledConnectors.length === 0}
        >
          <PlusIcon className="w-4 h-4" />
          {t("add_group_connection")}
        </Button>
      </div>

      {enabledConnectors.length === 0 && !loading && (
        <p className="text-sm text-slate-500 italic">
          {t("no_connectors_configured_hint")}
        </p>
      )}

      <BorderedTile>
        <DataTableTile
          data={loading ? [] : filteredConnections}
          columns={columns}
          emptyText={loading ? t("loading") : t("no_group_connections")}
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
            ? t("edit_group_connection")
            : t("add_group_connection")
        }
      >
        <GroupConnectionOverlay
          connection={editingConnection}
          connectors={editingConnection ? connectors : enabledConnectors}
          groups={groups}
          lockedGroupId={groupId}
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
