import { t } from "i18next";
import {
  PencilIcon,
  PlugIcon,
  PlusIcon,
  RefreshCwIcon,
  TrashIcon,
  UserIcon,
  UsersIcon,
} from "lucide-react";
import { useCallback, useEffect, useState } from "react";
import { useSearchParams } from "react-router";
import type {
  ConnectorCapability,
  ConnectorResponseDto,
  ConnectorTypeInfoDto,
} from "~/api";
import ConnectorFormOverlay from "~/components/Connectors/ConnectorFormOverlay";
import GroupConnectionsPanel from "~/components/Connectors/GroupConnectionsPanel";
import MemberConnectionsPanel from "~/components/Connectors/MemberConnectionsPanel";
import BorderedTile from "~/components/Tiles/BorderedTile";
import DataTableTile, { type Column } from "~/components/Tiles/DataTableTile";
import Button from "~/components/UI/Button";
import { useConfirm } from "~/components/UI/ConfirmModal/useConfirm";
import Modal from "~/components/UI/Modal/Modal";
import { PageHeader } from "~/components/UI/PageHeader";
import {
  handleDeleteConnector,
  handleSyncConnector,
  loadConnectorsPageData,
} from "./connectors.handlers";

type ConnectorsTab = "connectors" | "groups" | "members";

function formatCapabilityLabel(capability: ConnectorCapability): string {
  switch (capability) {
    case "GroupSync":
      return t("connector_capability_group_sync");
    case "UserProvisioning":
      return t("connector_capability_user_provisioning");
  }
}

/**
 * Administrative Connectors dashboard for configuring external connectors (e.g. Google Workspace,
 * future Vaultwarden) and managing their group and member connections in one place.
 *
 * @page
 * @component
 */
export default function ConnectorsPage() {
  const [searchParams, setSearchParams] = useSearchParams();
  const rawTab = searchParams.get("tab");

  const [loading, setLoading] = useState(true);
  const [connectors, setConnectors] = useState<ConnectorResponseDto[]>([]);
  const [connectorTypes, setConnectorTypes] = useState<ConnectorTypeInfoDto[]>(
    [],
  );
  const [syncingId, setSyncingId] = useState<number | null>(null);
  const [modalOpen, setModalOpen] = useState(false);
  const [editingConnector, setEditingConnector] = useState<
    ConnectorResponseDto | undefined
  >(undefined);
  const [confirmModal, confirm] = useConfirm();

  const showGroupsTab = connectors.some(
    (c) => c.enabled || c.groupConnectionCount > 0,
  );
  const showMembersTab = connectors.some(
    (c) =>
      (c.enabled && c.groupConnectionCount > 0) || c.memberConnectionCount > 0,
  );

  const activeTab: ConnectorsTab =
    rawTab === "groups" && showGroupsTab
      ? "groups"
      : rawTab === "members" && showMembersTab
        ? "members"
        : "connectors";

  const reload = useCallback(async () => {
    await loadConnectorsPageData({
      setConnectors,
      setConnectorTypes,
      setLoading,
    });
  }, []);

  useEffect(() => {
    reload();
  }, [reload]);

  const setActiveTab = (tab: ConnectorsTab) => {
    setSearchParams(tab === "connectors" ? {} : { tab }, { replace: true });
  };

  const connectorColumns: Column<ConnectorResponseDto>[] = [
    {
      header: t("name"),
      render: (item) => (
        <div className="flex flex-col">
          <span className="font-semibold text-slate-900">{item.name}</span>
          <span className="text-xs text-slate-500">{item.displayName}</span>
        </div>
      ),
    },
    {
      header: t("connector_capabilities"),
      render: (item) => (
        <div className="flex flex-wrap gap-1.5">
          {item.capabilities.map((cap) => (
            <span
              key={cap}
              className="text-xs font-medium px-2 py-0.5 rounded-full bg-blue-50 text-blue-700"
            >
              {formatCapabilityLabel(cap)}
            </span>
          ))}
        </div>
      ),
    },
    {
      header: t("status"),
      render: (item) => (
        <div className="flex flex-wrap gap-1.5">
          <span
            className={`text-xs font-semibold px-2 py-0.5 rounded-full ${
              item.enabled
                ? "bg-green-100 text-green-700"
                : "bg-slate-100 text-slate-600"
            }`}
          >
            {item.enabled ? t("enabled") : t("disabled")}
          </span>
          {item.dryRun && (
            <span className="text-xs font-semibold px-2 py-0.5 rounded-full bg-amber-100 text-amber-800">
              {t("connector_dry_run")}
            </span>
          )}
        </div>
      ),
    },
    {
      header: t("connections"),
      render: (item) => (
        <span className="text-sm text-slate-600">
          {item.groupConnectionCount} {t("groups").toLowerCase()} ·{" "}
          {item.memberConnectionCount} {t("members").toLowerCase()}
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
            disabled={
              !item.enabled ||
              item.groupConnectionCount === 0 ||
              syncingId === item.id
            }
            onClick={(e) => {
              e.stopPropagation();
              handleSyncConnector(item.id, setSyncingId);
            }}
          >
            <RefreshCwIcon
              className={`w-3.5 h-3.5 ${syncingId === item.id ? "animate-spin" : ""}`}
            />
            {t("sync_all")}
          </Button>
          <Button
            type="button"
            variant="secondary"
            className="px-2.5 py-1.5 text-xs"
            onClick={(e) => {
              e.stopPropagation();
              setEditingConnector(item);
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
              handleDeleteConnector(item.id, confirm, reload);
            }}
            aria-label={t("remove")}
          >
            <TrashIcon className="w-3.5 h-3.5" />
          </Button>
        </div>
      ),
    },
  ];

  const tabs: {
    id: ConnectorsTab;
    label: string;
    icon: typeof PlugIcon;
  }[] = [
    {
      id: "connectors",
      label: t("connectors_tab_providers"),
      icon: PlugIcon,
    },
    ...(showGroupsTab
      ? [
          {
            id: "groups" as const,
            label: t("connectors_tab_groups"),
            icon: UsersIcon,
          },
        ]
      : []),
    ...(showMembersTab
      ? [
          {
            id: "members" as const,
            label: t("connectors_tab_members"),
            icon: UserIcon,
          },
        ]
      : []),
  ];

  return (
    <div className="space-y-6">
      <PageHeader title={t("connectors")} backTo="/" />

      <div
        className="flex flex-wrap gap-2 border-b border-slate-200 pb-3"
        role="tablist"
      >
        {tabs.map((tab) => {
          const Icon = tab.icon;
          const isActive = activeTab === tab.id;
          return (
            <button
              key={tab.id}
              type="button"
              role="tab"
              aria-selected={isActive}
              onClick={() => setActiveTab(tab.id)}
              className={`inline-flex items-center gap-2 px-4 py-2 rounded-lg text-sm font-semibold transition-colors cursor-pointer ${
                isActive
                  ? "bg-(--board-primary) text-white shadow-sm"
                  : "bg-slate-100 text-slate-700 hover:bg-slate-200"
              }`}
            >
              <Icon className="w-4 h-4" />
              {tab.label}
            </button>
          );
        })}
      </div>

      {activeTab === "connectors" && (
        <div className="space-y-4">
          <div className="flex justify-end">
            <Button
              type="button"
              onClick={() => {
                setEditingConnector(undefined);
                setModalOpen(true);
              }}
            >
              <PlusIcon className="w-4 h-4" />
              {t("add_connector")}
            </Button>
          </div>

          <BorderedTile>
            <DataTableTile
              data={loading ? [] : connectors}
              columns={connectorColumns}
              emptyText={loading ? t("loading") : t("no_connectors_configured")}
            />
          </BorderedTile>
        </div>
      )}

      {activeTab === "groups" && (
        <GroupConnectionsPanel connectors={connectors} onChanged={reload} />
      )}

      {activeTab === "members" && (
        <MemberConnectionsPanel connectors={connectors} onChanged={reload} />
      )}

      <Modal
        isOpen={modalOpen}
        onClose={() => {
          setModalOpen(false);
          setEditingConnector(undefined);
        }}
        title={editingConnector ? t("edit_connector") : t("add_connector")}
      >
        <ConnectorFormOverlay
          connector={editingConnector}
          connectorTypes={connectorTypes}
          onSuccess={() => {
            setModalOpen(false);
            setEditingConnector(undefined);
            reload();
          }}
        />
      </Modal>

      {confirmModal}
    </div>
  );
}
