import type { PWAInstallElement } from "@khmyznikov/pwa-install";
import { CircleCheck, Download } from "lucide-react";
import { useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import KoalaMark from "~/components/KoalaMark";
import BorderedTile from "~/components/Tiles/BorderedTile";
import Button from "~/components/UI/Button";
import { isRunningAsApp } from "~/util/app-mode";

type InstallPromptEvent = NonNullable<PWAInstallElement["externalPromptEvent"]>;

// Chromium offers installing once, soon after the page loads and possibly before
// the install dialog below has loaded, so the offer is kept here for it.
let installPromptEvent: InstallPromptEvent | null = null;
if (typeof window !== "undefined") {
  window.addEventListener("beforeinstallprompt", (event) => {
    event.preventDefault();
    installPromptEvent = event as InstallPromptEvent;
  });
}

/**
 * Public page (`/app`) that helps anyone install Koala as an app, without
 * signing in. The button opens the install dialog of `@khmyznikov/pwa-install`:
 * where the browser allows it this installs Koala directly, elsewhere it shows
 * the steps for that browser and operating system, including in-app browsers.
 *
 * @page
 * @component
 */
export default function InstallApp() {
  const { t } = useTranslation();
  const dialogRef = useRef<PWAInstallElement>(null);
  const [dialogReady, setDialogReady] = useState(false);
  const [installed, setInstalled] = useState(false);
  const [runningAsApp] = useState(isRunningAsApp);

  useEffect(() => {
    if (runningAsApp) return;

    let active = true;
    const onInstalled = () => setInstalled(true);

    // The web component needs the browser, so it's only loaded here.
    void import("@khmyznikov/pwa-install").then(() => {
      const dialog = dialogRef.current;
      if (!active || !dialog) return;

      dialog.styles = { "--tint-color": "var(--board-primary)" };
      if (installPromptEvent) dialog.externalPromptEvent = installPromptEvent;
      dialog.addEventListener("pwa-install-success-event", onInstalled);
      setDialogReady(true);
    });

    return () => {
      active = false;
      dialogRef.current?.removeEventListener(
        "pwa-install-success-event",
        onInstalled,
      );
    };
  }, [runningAsApp]);

  const renderContent = () => {
    if (runningAsApp || installed) {
      return (
        <>
          <p className="flex items-center gap-2 text-gray-700">
            <CircleCheck className="shrink-0 text-green-600" size={20} />
            {t(runningAsApp ? "install_app_running" : "install_app_installed")}
          </p>
          <Button href="/">{t("install_app_open")}</Button>
        </>
      );
    }

    return (
      <>
        <Button
          disabled={!dialogReady}
          onClick={() => dialogRef.current?.showDialog(true)}
        >
          <Download size={18} />
          {t("install_app_button")}
        </Button>
        <pwa-install
          ref={dialogRef}
          manifest-url="/manifest.webmanifest"
          manual-apple="true"
          manual-chrome="true"
          disable-screenshots="true"
        />
      </>
    );
  };

  return (
    <main className="flex min-h-screen items-center justify-center bg-(--board-primary)/5 p-4">
      <BorderedTile className="w-full max-w-md bg-white">
        <div className="flex flex-col items-center gap-5 p-4 text-center">
          <svg viewBox="0 0 1024 1024" className="h-24 w-24" aria-hidden="true">
            <KoalaMark />
          </svg>
          <h1 className="text-2xl font-bold">{t("install_app_title")}</h1>
          <p className="text-gray-600">{t("install_app_description")}</p>
          {renderContent()}
        </div>
      </BorderedTile>
    </main>
  );
}
