// Lets the site work without the internet, and adds the headers without which browsers
// do not allow several processor threads (simple web hosts cannot send them).
const STORE = "speak2sheet-site";

addEventListener("install", () => skipWaiting());
addEventListener("activate", (event) => event.waitUntil(clients.claim()));

addEventListener("fetch", (event) => {
  const { request } = event;
  const url = new URL(request.url);
  if (request.method !== "GET" || url.origin !== location.origin || url.pathname.includes("/model/")) return;
  event.respondWith(answer(request));
});

async function answer(request) {
  const store = await caches.open(STORE);
  let response;
  try {
    response = await fetch(request);
    if (response.status === 200) store.put(request, response.clone()).catch(() => {});
  } catch (e) {
    response = await store.match(request, { ignoreSearch: true });
    if (!response) throw e;
  }
  const headers = new Headers(response.headers);
  headers.set("Cross-Origin-Opener-Policy", "same-origin");
  headers.set("Cross-Origin-Embedder-Policy", "require-corp");
  headers.set("Cross-Origin-Resource-Policy", "same-origin");
  return new Response(response.body, { status: response.status, statusText: response.statusText, headers });
}
