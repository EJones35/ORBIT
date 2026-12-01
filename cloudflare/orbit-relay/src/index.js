const ALLOWED_ORIGIN = "https://ejones35.github.io";
const KEY = "active-quick-tunnel";

function cors(origin) {
  const headers = {
    "Access-Control-Allow-Methods": "GET, POST, PUT, DELETE, OPTIONS",
    "Access-Control-Allow-Headers": "Authorization, Content-Type",
    "Access-Control-Max-Age": "86400",
    "Vary": "Origin"
  };
  if (origin === ALLOWED_ORIGIN) headers["Access-Control-Allow-Origin"] = ALLOWED_ORIGIN;
  return headers;
}

function json(data, status, origin) {
  return new Response(JSON.stringify(data), {
    status,
    headers: { "Content-Type": "application/json", "Cache-Control": "no-store", ...cors(origin) }
  });
}

export default {
  async fetch(request, env) {
    const url = new URL(request.url);
    const origin = request.headers.get("Origin") || "";
    if (request.method === "OPTIONS") {
      if (origin !== ALLOWED_ORIGIN) return new Response(null, { status: 403 });
      return new Response(null, { status: 204, headers: cors(origin) });
    }
    if (url.pathname === "/health" && request.method === "GET") {
      const tunnel = await env.ORBIT_TUNNELS.get(KEY);
      return json({ status: tunnel ? "ready" : "waiting", tunnelConnected: Boolean(tunnel) }, 200, origin);
    }
    if (url.pathname === "/internal/register" && request.method === "POST") {
      if (!env.ORBIT_REGISTER_SECRET || request.headers.get("Authorization") !== `Bearer ${env.ORBIT_REGISTER_SECRET}`)
        return json({ error: "Unauthorised" }, 401, origin);
      let body;
      try { body = await request.json(); } catch { return json({ error: "Invalid JSON" }, 400, origin); }
      let endpoint;
      try { endpoint = new URL(body.url); } catch { return json({ error: "Invalid tunnel URL" }, 400, origin); }
      if (endpoint.protocol !== "https:" || endpoint.username || endpoint.password || endpoint.port ||
          !/^[a-z0-9-]+\.trycloudflare\.com$/i.test(endpoint.hostname) ||
          endpoint.pathname !== "/" || endpoint.search || endpoint.hash)
        return json({ error: "Only a Cloudflare Quick Tunnel URL is accepted" }, 400, origin);
      await env.ORBIT_TUNNELS.put(KEY, endpoint.origin, { expirationTtl: 900 });
      return json({ status: "registered" }, 200, origin);
    }
    if (!url.pathname.startsWith("/api/") || !["GET", "POST", "PUT", "DELETE"].includes(request.method))
      return json({ error: "Not found" }, 404, origin);
    const tunnel = await env.ORBIT_TUNNELS.get(KEY);
    if (!tunnel) return json({ error: "Windows companion is offline" }, 503, origin);
    try {
      const target = new URL(url.pathname + url.search, tunnel);
      const headers = new Headers(request.headers);
      for (const h of ["Host", "Origin", "CF-Connecting-IP"]) headers.delete(h);
      const upstream = new Request(target, {
        method: request.method, headers,
        body: ["GET", "HEAD"].includes(request.method) ? undefined : request.body,
        redirect: "manual"
      });
      const response = await fetch(upstream);
      const responseHeaders = new Headers(response.headers);
      for (const [key, value] of Object.entries(cors(origin))) responseHeaders.set(key, value);
      responseHeaders.set("Cache-Control", "no-store");
      return new Response(response.body, { status: response.status, statusText: response.statusText, headers: responseHeaders });
    } catch {
      return json({ error: "Could not reach the Windows companion" }, 502, origin);
    }
  }
};
