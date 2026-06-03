import {
  getRequestHeaders,
  getRequestURL,
  readRawBody,
  send,
  setHeader,
  setResponseStatus
} from "h3";

const blockedResponseHeaders = new Set(["content-encoding", "content-length", "transfer-encoding"]);

export default defineEventHandler(async (event) => {
  const path = event.context.params?.path ?? "";
  const apiBase = process.env.NUXT_API_PROXY_BASE ?? "http://localhost:5080/api";
  const target = `${apiBase.replace(/\/$/, "")}/${path}${getRequestURL(event).search}`;
  const headers = new Headers();

  for (const [key, value] of Object.entries(getRequestHeaders(event))) {
    if (value && key.toLowerCase() !== "host") {
      headers.set(key, value);
    }
  }

  const method = event.method.toUpperCase();
  const body = method === "GET" || method === "HEAD" ? undefined : await readRawBody(event, false);
  const response = await fetch(target, { method, headers, body });

  setResponseStatus(event, response.status, response.statusText);
  response.headers.forEach((value, key) => {
    if (!blockedResponseHeaders.has(key.toLowerCase())) {
      setHeader(event, key, value);
    }
  });

  return send(event, Buffer.from(await response.arrayBuffer()));
});
