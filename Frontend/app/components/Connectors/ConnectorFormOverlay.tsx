import { t } from "i18next";
import type React from "react";
import { useState } from "react";
import toast from "react-hot-toast";
import {
  type ConnectorResponseDto,
  type ConnectorType,
  type ConnectorTypeInfoDto,
  postConnectors,
  putConnectorsById,
} from "~/api";
import Button from "~/components/UI/Button";
import Checkbox from "~/components/UI/Checkbox";
import Form from "~/components/UI/Form/Form";
import Input from "~/components/UI/Input";
import Select from "~/components/UI/Select";
import TextArea from "~/components/UI/TextArea";
import { appendErrorMessage } from "~/util/error.util";

interface GoogleWorkspaceConfig {
  impersonatedAdminEmail: string;
  serviceAccountKeyPath: string;
  serviceAccountKeyJson: string;
}

function parseGoogleWorkspaceConfig(
  configurationJson?: string | null,
): GoogleWorkspaceConfig {
  if (!configurationJson) {
    return {
      impersonatedAdminEmail: "",
      serviceAccountKeyPath: "",
      serviceAccountKeyJson: "",
    };
  }
  try {
    const parsed = JSON.parse(configurationJson);
    return {
      impersonatedAdminEmail: parsed.impersonatedAdminEmail ?? "",
      serviceAccountKeyPath: parsed.serviceAccountKeyPath ?? "",
      serviceAccountKeyJson: parsed.serviceAccountKeyJson ?? "",
    };
  } catch {
    return {
      impersonatedAdminEmail: "",
      serviceAccountKeyPath: "",
      serviceAccountKeyJson: "",
    };
  }
}

interface ConnectorFormOverlayProps {
  connector?: ConnectorResponseDto;
  connectorTypes: ConnectorTypeInfoDto[];
  onSuccess: () => void;
}

/**
 * Modal form overlay for creating or editing a configured external connector.
 */
export default function ConnectorFormOverlay({
  connector,
  connectorTypes,
  onSuccess,
}: ConnectorFormOverlayProps) {
  const isEditing = Boolean(connector);
  const initialType: ConnectorType =
    connector?.type ?? connectorTypes[0]?.type ?? "GoogleWorkspace";

  const [name, setName] = useState(connector?.name ?? "");
  const [type, setType] = useState<ConnectorType>(initialType);
  const [enabled, setEnabled] = useState(connector?.enabled ?? false);
  const [dryRun, setDryRun] = useState(connector?.dryRun ?? false);
  const [allowMemberOverride, setAllowMemberOverride] = useState(
    connector?.allowMemberOverride ?? true,
  );
  const [gwsConfig, setGwsConfig] = useState<GoogleWorkspaceConfig>(() =>
    parseGoogleWorkspaceConfig(connector?.configurationJson),
  );
  const [clearKeyJson, setClearKeyJson] = useState(false);
  const [saving, setSaving] = useState(false);

  const hasStoredKeyJson =
    connector?.configuredSecrets?.includes("serviceAccountKeyJson") ?? false;

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!name.trim()) return;

    setSaving(true);
    try {
      const configurationJson = JSON.stringify({
        impersonatedAdminEmail: gwsConfig.impersonatedAdminEmail.trim(),
        serviceAccountKeyPath: gwsConfig.serviceAccountKeyPath.trim() || null,
        serviceAccountKeyJson: gwsConfig.serviceAccountKeyJson.trim() || null,
      });

      if (isEditing && connector) {
        const res = await putConnectorsById({
          path: { id: connector.id },
          body: {
            name: name.trim(),
            enabled,
            dryRun,
            allowMemberOverride,
            configurationJson,
            clearSecrets: clearKeyJson ? ["serviceAccountKeyJson"] : [],
          },
        });

        if (res.error) {
          throw res.error;
        }
        toast.success(t("connector_updated"));
      } else {
        const res = await postConnectors({
          body: {
            name: name.trim(),
            type,
            enabled,
            dryRun,
            allowMemberOverride,
            configurationJson,
          },
        });

        if (res.error) {
          throw res.error;
        }
        toast.success(t("connector_created"));
      }

      onSuccess();
    } catch (err) {
      console.error("Failed saving connector:", err);
      toast.error(appendErrorMessage(t("connector_save_failed"), err));
    } finally {
      setSaving(false);
    }
  };

  return (
    <Form onSubmit={handleSubmit} className="space-y-4">
      <Input
        label={t("connector_name")}
        placeholder="Google Workspace"
        value={name}
        onChange={(e: React.ChangeEvent<HTMLInputElement>) =>
          setName(e.target.value)
        }
        required
      />

      <Select
        label={t("connector_type")}
        value={type}
        disabled={isEditing}
        onChange={(e: React.ChangeEvent<HTMLSelectElement>) =>
          setType(e.target.value as ConnectorType)
        }
        options={
          connectorTypes.length > 0
            ? connectorTypes.map((ct) => ({
                value: ct.type,
                label: ct.displayName,
              }))
            : [{ value: "GoogleWorkspace", label: "Google Workspace" }]
        }
      />

      <div className="flex flex-col gap-2.5 rounded-lg border border-slate-200 bg-slate-50 p-3">
        <Checkbox
          label={t("connector_enabled")}
          checked={enabled}
          onChange={(e: React.ChangeEvent<HTMLInputElement>) =>
            setEnabled(e.target.checked)
          }
        />
        <Checkbox
          label={t("connector_dry_run")}
          checked={dryRun}
          onChange={(e: React.ChangeEvent<HTMLInputElement>) =>
            setDryRun(e.target.checked)
          }
        />
        <Checkbox
          label={t("connector_allow_member_override")}
          checked={allowMemberOverride}
          onChange={(e: React.ChangeEvent<HTMLInputElement>) =>
            setAllowMemberOverride(e.target.checked)
          }
        />
      </div>

      {type === "GoogleWorkspace" && (
        <div className="space-y-3 border-t border-slate-200 pt-3">
          <Input
            label={t("connector_gws_admin_email")}
            type="email"
            placeholder="admin-sync@example.org"
            value={gwsConfig.impersonatedAdminEmail}
            onChange={(e: React.ChangeEvent<HTMLInputElement>) =>
              setGwsConfig({
                ...gwsConfig,
                impersonatedAdminEmail: e.target.value,
              })
            }
          />

          <div className="space-y-1.5">
            <TextArea
              label={t("connector_gws_key_json")}
              placeholder={
                hasStoredKeyJson && !clearKeyJson
                  ? t("connector_secret_configured_placeholder")
                  : '{"type": "service_account", ...}'
              }
              value={gwsConfig.serviceAccountKeyJson}
              onChange={(e: React.ChangeEvent<HTMLTextAreaElement>) => {
                setClearKeyJson(false);
                setGwsConfig({
                  ...gwsConfig,
                  serviceAccountKeyJson: e.target.value,
                });
              }}
            />
            {hasStoredKeyJson && (
              <Checkbox
                label={t("connector_clear_stored_key")}
                checked={clearKeyJson}
                onChange={(e: React.ChangeEvent<HTMLInputElement>) => {
                  setClearKeyJson(e.target.checked);
                  if (e.target.checked) {
                    setGwsConfig({ ...gwsConfig, serviceAccountKeyJson: "" });
                  }
                }}
              />
            )}
          </div>

          <Input
            label={t("connector_gws_key_path")}
            placeholder="/secrets/google-sa.json"
            value={gwsConfig.serviceAccountKeyPath}
            onChange={(e: React.ChangeEvent<HTMLInputElement>) =>
              setGwsConfig({
                ...gwsConfig,
                serviceAccountKeyPath: e.target.value,
              })
            }
          />
        </div>
      )}

      <div className="flex justify-end pt-2">
        <Button type="submit" disabled={saving || !name.trim()}>
          {saving ? t("saving") : isEditing ? t("save") : t("create")}
        </Button>
      </div>
    </Form>
  );
}
