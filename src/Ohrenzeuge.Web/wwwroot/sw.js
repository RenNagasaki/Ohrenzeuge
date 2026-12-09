// Service Worker: App-Dateien network-first mit Cache-Fallback, jsQR und Schriften cache-first.
// Anfragen an /api/* und an Apple-Domains werden nie gecacht. Die Nummer steht in version.js (dort hochzählen).
importScripts("version.js");
const VERSION = `ohrenzeuge-v${self.OZ_VERSION}`;
const SHELL = [
  "./", "./index.html", "./style.css", "./version.js", "./editions.js", "./keys.js", "./volume.js", "./matching.js", "./prepare.js", "./audio.js", "./rooms.js", "./favorites.js", "./app.js",
  "./manifest.webmanifest", "./icons/icon-192.png", "./icons/icon-512.png", "./icons/apple-touch-icon.png"
];
const CDN_HOSTS = ["cdn.jsdelivr.net", "fonts.googleapis.com", "fonts.gstatic.com"];

self.addEventListener("install", (e) => {
  e.waitUntil(caches.open(VERSION).then((c) => c.addAll(SHELL)).then(() => self.skipWaiting()));
});

self.addEventListener("activate", (e) => {
  e.waitUntil(
    caches.keys()
      .then((keys) => Promise.all(keys.filter((k) => k !== VERSION).map((k) => caches.delete(k))))
      .then(() => self.clients.claim())
  );
});

self.addEventListener("fetch", (e) => {
  const req = e.request;
  if (req.method !== "GET") return;
  const url = new URL(req.url);

  // Eigene Dateien: erst Netz (damit Updates sofort ankommen), sonst Cache. Die API nie.
  if (url.origin === self.location.origin) {
    // API und SignalR-Hub (Raum, SPEC 17) nie.
    if (url.pathname.startsWith("/api/") || url.pathname.startsWith("/hub/")) return;
    // Karten- und Raumlinks (/c/…, /r/…) liefern immer index.html: nicht je Link cachen, offline die App-Hülle zeigen.
    if (url.pathname.startsWith("/c/") || url.pathname.startsWith("/r/")) {
      e.respondWith(fetch(req).catch(() => caches.match("./index.html")));
      return;
    }
    e.respondWith(
      fetch(req)
        .then((res) => {
          if (res.ok) {
            const copy = res.clone();
            caches.open(VERSION).then((c) => c.put(req, copy));
          }
          return res;
        })
        .catch(() => caches.match(req, { ignoreSearch: true }))
    );
    return;
  }

  // QR-Bibliothek und Schriften: aus dem Cache, sonst einmal laden
  if (CDN_HOSTS.includes(url.hostname)) {
    e.respondWith(
      caches.match(req).then((hit) => hit || fetch(req).then((res) => {
        const copy = res.clone();
        caches.open(VERSION).then((c) => c.put(req, copy));
        return res;
      }))
    );
  }
  // Alles andere (Apple Music) wird nicht angefasst.
});
