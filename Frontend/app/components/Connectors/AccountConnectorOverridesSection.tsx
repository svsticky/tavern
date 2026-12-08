import { t } from "i18next";
import type React from "react";
import { useCallback, useEffect, useState } from "react";
import toast from "react-hot-toast";
import {
  deleteConnectorsMemberConnectionsById,
  getConnectorsMemberConfigurable,
  getConnectorsMemberConnections,
  type MemberConfigurableConnectorDto,
  type MemberConnectorConnectionResponseDto,
  postConnectorsMemberConnections,
  putConnectorsMemberConnectionsById,
} from "~/api";
import Tile from "~/components/Tiles/Tile";
import Button from "~/components/UI/Button";
import { FormHeader } from "~/components/UI/Form/FormHeader";
import Input from "~/components/UI/Input";
import { appendErrorMessage } from "~/util/error.util";

interface AccountConnectorOverridesSectionProps {
  memberId: string;
  primaryEmail?: string | null;
}

/**
 * Self-service section on the member Account page allowing members to configure
 * per-connector external identifier overrides (e.g., an alternate email for Google Workspace).
 * Renders nothing when no enabled connectors allow member overrides.
 */
export default function AccountConnectorOverridesSection({
  memberId,
  primaryEmail,
}: AccountConnectorOverridesSectionProps) {
  const [connectors, setConnectors] = useState<
    MemberConfigurableConnectorDto[]
  >([]);
  const [connectionsByConnector, setConnectionsByConnector] = useState<
    Record<number, MemberConnectorConnectionResponseDto>
  >({});
  const [draftValues, setDraftValues] = useState<Record<number, string>>({});
  const [savingConnectorId, setSavingConnectorId] = useState<number | null>(
    null,
  );

  const loadData = useCallback(async () => {
    try {
      const configurableRes = await getConnectorsMemberConfigurable();
      const configurable = configurableRes.data ?? [];
      setConnectors(configurable);

      if (configurable.length === 0) {
        return;
      }

      const memberConnsRes = await getConnectorsMemberConnections({
        query: { memberId },
      });

      const byConnector: Record<number, MemberConnectorConnectionResponseDto> =
        {};
      const drafts: Record<number, string> = {};

      for (const c of configurable) {
        drafts[c.id] = "";
      }

      for (const conn of memberConnsRes.data ?? []) {
        byConnector[conn.connectorId] = conn;
        drafts[conn.connectorId] = conn.externalIdentifier ?? "";
      }

      setConnectionsByConnector(byConnector);
      setDraftValues(drafts);
    } catch (err) {
      console.error("Failed loading account connector overrides:", err);
    }
  }, [memberId]);

  useEffect(() => {
    loadData();
  }, [loadData]);

  if (connectors.length === 0) {
    return null;
  }

  const handleSave = async (connector: MemberConfigurableConnectorDto) => {
    const existing = connectionsByConnector[connector.id];
    const trimmed = (draftValues[connector.id] ?? "").trim();

    setSavingConnectorId(connector.id);
    try {
      if (!trimmed) {
        if (existing) {
          const res = await deleteConnectorsMemberConnectionsById({
            path: { id: existing.id },
          });
          if (res.error) throw res.error;
          toast.success(t("member_connection_deleted"));
        }
      } else if (existing) {
        const res = await putConnectorsMemberConnectionsById({
          path: { id: existing.id },
          body: { externalIdentifier: trimmed },
        });
        if (res.error) throw res.error;
        toast.success(t("member_connection_updated"));
      } else {
        const res = await postConnectorsMemberConnections({
          body: {
            memberId,
            connectorId: connector.id,
            externalIdentifier: trimmed,
          },
        });
        if (res.error) throw res.error;
        toast.success(t("member_connection_created"));
      }

      await loadData();
    } catch (err) {
      console.error("Failed saving connector override:", err);
      toast.error(appendErrorMessage(t("member_connection_save_failed"), err));
    } finally {
      setSavingConnectorId(null);
    }
  };

  return (
    <section>
      <FormHeader title={t("connector_overrides")} />
      <Tile className="space-y-4 p-5 bg-gray-50 border border-gray-100">
        <p className="text-sm text-gray-600">{t("connector_overrides_desc")}</p>
        {connectors.map((connector) => {
          const existing = connectionsByConnector[connector.id];
          const savedVal = existing?.externalIdentifier ?? "";
          const currentVal = draftValues[connector.id] ?? "";
          const isDirty = currentVal.trim() !== savedVal;
          const isSaving = savingConnectorId === connector.id;

          return (
            <div
              key={connector.id}
              className="flex flex-col sm:flex-row sm:items-end gap-3"
            >
              <div className="flex-1">
                <Input
                  label={connector.name}
                  type="email"
                  placeholder={primaryEmail || "name@example.org"}
                  value={currentVal}
                  onChange={(e: React.ChangeEvent<HTMLInputElement>) =>
                    setDraftValues((prev) => ({
                      ...prev,
                      [connector.id]: e.target.value,
                    }))
                  }
                />
              </div>
              <Button
                type="button"
                variant="secondary"
                disabled={isSaving || !isDirty}
                onClick={() => handleSave(connector)}
              >
                {isSaving ? t("saving") : t("save")}
              </Button>
            </div>
          );
        })}
      </Tile>
    </section>
  );
}
