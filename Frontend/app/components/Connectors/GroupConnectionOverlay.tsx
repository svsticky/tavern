import { t } from "i18next";
import type React from "react";
import { useState } from "react";
import toast from "react-hot-toast";
import {
  type ConnectorResponseDto,
  type GroupConnectorConnectionResponseDto,
  type GroupResponseDto,
  postConnectorsGroupConnections,
  putConnectorsGroupConnectionsById,
} from "~/api";
import Button from "~/components/UI/Button";
import Checkbox from "~/components/UI/Checkbox";
import Form from "~/components/UI/Form/Form";
import Input from "~/components/UI/Input";
import Select from "~/components/UI/Select";
import { appendErrorMessage } from "~/util/error.util";

interface GroupConnectionOverlayProps {
  connection?: GroupConnectorConnectionResponseDto;
  connectors: ConnectorResponseDto[];
  groups?: GroupResponseDto[];
  lockedGroupId?: number;
  onSuccess: () => void;
}

/**
 * Modal form overlay for linking a Tavern group to an external connector or editing an existing link.
 */
export default function GroupConnectionOverlay({
  connection,
  connectors,
  groups = [],
  lockedGroupId,
  onSuccess,
}: GroupConnectionOverlayProps) {
  const isEditing = Boolean(connection);
  const [groupId, setGroupId] = useState<string>(
    String(connection?.groupId ?? lockedGroupId ?? groups[0]?.id ?? ""),
  );
  const [connectorId, setConnectorId] = useState<string>(
    String(connection?.connectorId ?? connectors[0]?.id ?? ""),
  );
  const [externalIdentifier, setExternalIdentifier] = useState(
    connection?.externalIdentifier ?? "",
  );
  const [syncImmediately, setSyncImmediately] = useState(false);
  const [saving, setSaving] = useState(false);

  const selectedConnector = connectors.find(
    (c) => String(c.id) === connectorId,
  );

  const identifierPlaceholder =
    selectedConnector?.type === "GoogleWorkspace"
      ? "committee@example.org"
      : t("connector_external_identifier_placeholder");

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!externalIdentifier.trim()) return;

    setSaving(true);
    try {
      if (isEditing && connection) {
        const res = await putConnectorsGroupConnectionsById({
          path: { id: connection.id },
          body: {
            externalIdentifier: externalIdentifier.trim(),
            metadataJson: connection.metadataJson ?? null,
          },
        });
        if (res.error) throw res.error;
        toast.success(t("group_connection_updated"));
      } else {
        const res = await postConnectorsGroupConnections({
          body: {
            groupId: Number(groupId),
            connectorId: Number(connectorId),
            externalIdentifier: externalIdentifier.trim(),
            syncImmediately,
          },
        });
        if (res.error) throw res.error;
        toast.success(t("group_connection_created"));
      }
      onSuccess();
    } catch (err) {
      console.error("Failed saving group connection:", err);
      toast.error(appendErrorMessage(t("group_connection_save_failed"), err));
    } finally {
      setSaving(false);
    }
  };

  return (
    <Form onSubmit={handleSubmit} className="space-y-4">
      {!lockedGroupId && !isEditing && (
        <Select
          label={t("group")}
          value={groupId}
          onChange={(e: React.ChangeEvent<HTMLSelectElement>) =>
            setGroupId(e.target.value)
          }
          options={groups.map((g) => ({
            value: g.id,
            label: g.name,
          }))}
          required
        />
      )}

      {!isEditing && (
        <Select
          label={t("connector")}
          value={connectorId}
          onChange={(e: React.ChangeEvent<HTMLSelectElement>) =>
            setConnectorId(e.target.value)
          }
          options={connectors.map((c) => ({
            value: c.id,
            label: `${c.name} (${c.displayName})`,
          }))}
          required
        />
      )}

      {isEditing && connection && (
        <div className="rounded-lg border border-slate-200 bg-slate-50 px-3 py-2 text-sm text-slate-700">
          <span className="font-semibold">{connection.groupName}</span>
          {" · "}
          <span>{connection.connectorName}</span>
        </div>
      )}

      <Input
        label={t("connector_external_group_identifier")}
        placeholder={identifierPlaceholder}
        value={externalIdentifier}
        onChange={(e: React.ChangeEvent<HTMLInputElement>) =>
          setExternalIdentifier(e.target.value)
        }
        required
      />

      {!isEditing && selectedConnector?.enabled && (
        <Checkbox
          label={t("connector_sync_immediately")}
          checked={syncImmediately}
          onChange={(e: React.ChangeEvent<HTMLInputElement>) =>
            setSyncImmediately(e.target.checked)
          }
        />
      )}

      <div className="flex justify-end pt-2">
        <Button
          type="submit"
          disabled={
            saving ||
            !externalIdentifier.trim() ||
            (!isEditing && (!groupId || !connectorId))
          }
        >
          {saving ? t("saving") : isEditing ? t("save") : t("add")}
        </Button>
      </div>
    </Form>
  );
}
