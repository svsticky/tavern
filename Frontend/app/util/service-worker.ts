/**
 * Registers the service worker (`public/sw.js`), which shows Koala's own page when
 * there's no internet and, once turned on, push notifications.
 */
export async function registerServiceWorker(): Promise<void> {
  if (typeof window === "undefined" || !("serviceWorker" in navigator)) return;
  try {
    await navigator.serviceWorker.register("/sw.js");
  } catch (error) {
    console.warn("Could not register the service worker.", error);
  }
}
