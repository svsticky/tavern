import { t } from "i18next";
import type React from "react";
import { useEffect, useState } from "react";
import toast from "react-hot-toast";
import {
  type ConnectorResponseDto,
  getConnectorsEligibleByMemberId,
  getConnectorsMemberConnections,
  type MemberConnectorConnectionResponseDto,
  type MemberResponseDto,
  postConnectorsMemberConnections,
  putConnectorsMemberConnectionsById,
} from "~/api";
import SearchMemberOverlay from "~/components/Member/SearchMemberOverlay";
import Button from "~/components/UI/Button";
import Form from "~/components/UI/Form/Form";
import Input from "~/components/UI/Input";
import Select from "~/components/UI/Select";
import { appendErrorMessage } from "~/util/error.util";

interface MemberConnectionOverlayProps {
  connection?: MemberConnectorConnectionResponseDto;
  /** Pre-filtered eligible connectors when lockedMember is provided. */
  connectors: ConnectorResponseDto[];
  lockedMember?: { id: string; name: string; email?: string };
  onSuccess: () => void;
}

/**
 * Modal form overlay for creating or editing a member's external identifier override for a connector.
 * Connectors are strictly group-scoped: only enabled connectors linked to at least one active group
 * of the selected member are eligible.
 */
export default function MemberConnectionOverlay({
  connection,
  connectors,
  lockedMember,
  onSuccess,
}: MemberConnectionOverlayProps) {
  const isEditing = Boolean(connection);
  const [selectedMember, setSelectedMember] = useState<{
    id: string;
    name: string;
    email?: string;
  } | null>(
    connection
      ? {
          id: connection.memberId,
          name: connection.memberName,
          email: connection.memberEmail,
        }
      : (lockedMember ?? null),
  );
  const [eligibleConnectors, setEligibleConnectors] = useState<
    ConnectorResponseDto[]
  >(lockedMember || isEditing ? connectors : []);
  const [loadingEligible, setLoadingEligible] = useState(false);
  const [connectorId, setConnectorId] = useState<string>(
    String(connection?.connectorId ?? connectors[0]?.id ?? ""),
  );
  const [externalIdentifier, setExternalIdentifier] = useState(
    connection?.externalIdentifier ?? "",
  );
  const [saving, setSaving] = useState(false);

  // When selecting a member dynamically (from the global Admin Connectors Members tab),
  // fetch only the enabled connectors linked to that member's active groups.
  useEffect(() => {
    if (isEditing || lockedMember || !selectedMember) return;

    let cancelled = false;
    setLoadingEligible(true);

    Promise.all([
      getConnectorsEligibleByMemberId({
        path: { memberId: selectedMember.id },
      }),
      getConnectorsMemberConnections({
        query: { memberId: selectedMember.id },
      }),
    ])
      .then(([eligibleRes, existingRes]) => {
        if (cancelled) return;
        const existingIds = new Set(
          (existingRes.data ?? []).map((c) => c.connectorId),
        );
        const available = (eligibleRes.data ?? []).filter(
          (c) => !existingIds.has(c.id),
        );
        setEligibleConnectors(available);
        setConnectorId(available[0] ? String(available[0].id) : "");
      })
      .catch((err) => {
        console.error("Failed loading eligible connectors for member:", err);
        if (!cancelled) {
          setEligibleConnectors([]);
          setConnectorId("");
        }
      })
      .finally(() => {
        if (!cancelled) setLoadingEligible(false);
      });

    return () => {
      cancelled = true;
    };
  }, [isEditing, lockedMember, selectedMember]);

  const selectableConnectors = lockedMember ? connectors : eligibleConnectors;
  const selectedConnector = selectableConnectors.find(
    (c) => String(c.id) === connectorId,
  );

  const identifierPlaceholder =
    selectedConnector?.type === "GoogleWorkspace"
      ? "name@example.org"
      : t("connector_external_identifier_placeholder");

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!selectedMember) return;

    setSaving(true);
    try {
      if (isEditing && connection) {
        const res = await putConnectorsMemberConnectionsById({
          path: { id: connection.id },
          body: {
            externalIdentifier: externalIdentifier.trim() || null,
          },
        });
        if (res.error) throw res.error;
        toast.success(t("member_connection_updated"));
      } else {
        const res = await postConnectorsMemberConnections({
          body: {
            memberId: selectedMember.id,
            connectorId: Number(connectorId),
            externalIdentifier: externalIdentifier.trim(),
          },
        });
        if (res.error) throw res.error;
        toast.success(t("member_connection_created"));
      }
      onSuccess();
    } catch (err) {
      console.error("Failed saving member connection:", err);
      toast.error(appendErrorMessage(t("member_connection_save_failed"), err));
    } finally {
      setSaving(false);
    }
  };

  if (!isEditing && !selectedMember) {
    return (
      <div className="space-y-3">
        <p className="text-sm text-slate-600">
          {t("connector_select_member_prompt")}
        </p>
        <SearchMemberOverlay
          selectText={t("select")}
          loading={false}
          onSelect={(member: MemberResponseDto) => {
            if (!member.id) return;
            setSelectedMember({
              id: member.id,
              name: `${member.firstName ?? ""} ${member.lastName ?? ""}`.trim(),
              email: member.email ?? undefined,
            });
          }}
        />
      </div>
    );
  }

  return (
    <Form onSubmit={handleSubmit} className="space-y-4">
      <div className="flex items-center justify-between rounded-lg border border-slate-200 bg-slate-50 px-3 py-2 text-sm text-slate-700">
        <div>
          <span className="font-semibold">{selectedMember?.name}</span>
          {selectedMember?.email && (
            <span className="ml-2 text-slate-500">
              ({selectedMember.email})
            </span>
          )}
        </div>
        {!isEditing && !lockedMember && (
          <button
            type="button"
            className="text-xs font-semibold text-(--board-primary) hover:underline cursor-pointer"
            onClick={() => {
              setSelectedMember(null);
              setEligibleConnectors([]);
              setConnectorId("");
            }}
          >
            {t("change")}
          </button>
        )}
      </div>

      {!isEditing && loadingEligible ? (
        <p className="text-sm text-slate-500">{t("loading")}</p>
      ) : !isEditing && selectableConnectors.length === 0 ? (
        <p className="text-sm text-slate-500 italic">
          {t("connector_member_not_eligible_hint")}
        </p>
      ) : (
        <>
          {!isEditing ? (
            <Select
              label={t("connector")}
              value={connectorId}
              onChange={(e: React.ChangeEvent<HTMLSelectElement>) =>
                setConnectorId(e.target.value)
              }
              options={selectableConnectors.map((c) => ({
                value: c.id,
                label: `${c.name} (${c.displayName})`,
              }))}
              required
            />
          ) : (
            connection && (
              <div className="text-sm text-slate-600">
                <span className="font-medium">{t("connector")}:</span>{" "}
                {connection.connectorName}
              </div>
            )
          )}

          <Input
            label={t("connector_external_member_identifier")}
            placeholder={identifierPlaceholder}
            value={externalIdentifier}
            onChange={(e: React.ChangeEvent<HTMLInputElement>) =>
              setExternalIdentifier(e.target.value)
            }
            required={!isEditing}
          />

          <div className="flex justify-end pt-2">
            <Button
              type="submit"
              disabled={
                saving ||
                (!isEditing && (!externalIdentifier.trim() || !connectorId))
              }
            >
              {saving ? t("saving") : isEditing ? t("save") : t("add")}
            </Button>
          </div>
        </>
      )}
    </Form>
  );
}
