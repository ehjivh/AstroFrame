"use strict";

// AstroFrame Web版 Service Worker
const CACHE_NAME = "astroframe-web-v1";
const APP_SHELL_URLS = [
  "./",
  "./index.html",
  "./manifest.webmanifest",
  "./icons/icon-512.png",
];

/* ====== キャッシュ・通信ヘルパー ====== */
function putInCache(request, response) {
  const copy = response.clone();
  caches.open(CACHE_NAME).then((cache) => cache.put(request, copy));
}

function networkFirst(request, { cacheOnlyOk = false, matchOptions } = {}) {
  return fetch(request)
    .then((response) => {
      if (!cacheOnlyOk || response.ok) {
        putInCache(request, response);
      }
      return response;
    })
    .catch(() => caches.match(request, matchOptions));
}

/* ====== ライフサイクルイベント ====== */
self.addEventListener("install", (event) => {
  event.waitUntil(
    caches
      .open(CACHE_NAME)
      .then((cache) => cache.addAll(APP_SHELL_URLS))
      .then(() => self.skipWaiting())
  );
});

self.addEventListener("activate", (event) => {
  event.waitUntil(
    caches
      .keys()
      .then((keys) =>
        Promise.all(keys.filter((key) => key !== CACHE_NAME).map((key) => caches.delete(key)))
      )
      .then(() => self.clients.claim())
  );
});

/* ====== リクエストハンドラ ====== */
self.addEventListener("fetch", (event) => {
  if (event.request.method !== "GET") return;

  const url = new URL(event.request.url);
  if (url.origin === self.location.origin) {
    // 同一オリジン: ネットワーク優先、失敗時はキャッシュ（オフライン起動）
    event.respondWith(networkFirst(event.request, { matchOptions: { ignoreSearch: true } }));
    return;
  }

  // 外部API（気象庁・CelesTrak）: ネットワーク優先、失敗時は直近キャッシュ
  event.respondWith(networkFirst(event.request, { cacheOnlyOk: true }));
});
