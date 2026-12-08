import { t } from "i18next";
import toast from "react-hot-toast";
import {
  type ConnectorResponseDto,
  type ConnectorTypeInfoDto,
  deleteConnectorsById,
  getConnectors,
  getConnectorsTypes,
  postConnectorsByIdSync,
} from "~/api";
import { appendErrorMessage } from "~/util/error.util";

export async function loadConnectorsPageData({
  setConnectors,
  setConnectorTypes,
  setLoading,
}: {
  setConnectors: (connectors: ConnectorResponseDto[]) => void;
  setConnectorTypes: (types: ConnectorTypeInfoDto[]) => void;
  setLoading: (loading: boolean) => void;
}) {
  setLoading(true);
  try {
    const [connectorsRes, typesRes] = await Promise.all([
      getConnectors(),
      getConnectorsTypes(),
    ]);

    if (connectorsRes.data) {
      setConnectors(connectorsRes.data);
    }
    if (typesRes.data) {
      setConnectorTypes(typesRes.data);
    }
  } catch (err) {
    console.error("Failed loading connectors:", err);
    toast.error(appendErrorMessage(t("failed_fetching"), err));
  } finally {
    setLoading(false);
  }
}

export async function handleDeleteConnector(
  id: number,
  confirm: (message: string) => Promise<boolean>,
  onDeleted: () => Promise<void>,
) {
  if (!(await confirm(t("connector_delete_confirm")))) {
    return;
  }

  try {
    const res = await deleteConnectorsById({ path: { id } });
    if (res.error) throw res.error;
    toast.success(t("connector_deleted"));
    await onDeleted();
  } catch (err) {
    console.error("Failed deleting connector:", err);
    toast.error(appendErrorMessage(t("connector_delete_failed"), err));
  }
}

export async function handleSyncConnector(
  id: number,
  setSyncingId: (id: number | null) => void,
) {
  setSyncingId(id);
  try {
    const res = await postConnectorsByIdSync({ path: { id } });
    if (res.error) throw res.error;
    toast.success(t("connector_sync_enqueued"));
  } catch (err) {
    console.error("Failed syncing connector:", err);
    toast.error(appendErrorMessage(t("connector_sync_failed"), err));
  } finally {
    setSyncingId(null);
  }
}
