// Serves the dashboard pages with sample /api/* data, to check them in a browser without the
// WebView2 host. Pages come straight from src/KeyStats.Dashboard/wwwroot, so an edit shows on
// reload. GET /api/<route> answers api/<route>.json; the query string is ignored. Write routes
// (POST) are not simulated. Listens on 127.0.0.1 only.
//
//   node tools/sample-site/serve.mjs [port]     (default 8500)

import { readFile } from "node:fs/promises";
import { createServer } from "node:http";
import { extname, join, normalize, resolve, sep } from "node:path";
import { fileURLToPath } from "node:url";

const here = fileURLToPath(new URL(".", import.meta.url));
const wwwroot = join(here, "..", "..", "src", "KeyStats.Dashboard", "wwwroot");
const api = join(here, "api");

const types = {
  ".html": "text/html; charset=utf-8",
  ".js": "text/javascript; charset=utf-8",
  ".mjs": "text/javascript; charset=utf-8",
  ".css": "text/css; charset=utf-8",
  ".json": "application/json; charset=utf-8",
  ".svg": "image/svg+xml",
  ".png": "image/png",
  ".ico": "image/x-icon",
  ".woff2": "font/woff2",
};

/**
 * File under root for the URL path, or null when the path leaves root, holds a NUL byte or
 * is not valid percent-encoding.
 */
export function inside(root, path) {
  let decoded;
  try {
    decoded = decodeURIComponent(path);
  } catch {
    return null;
  }
  if (decoded.includes("\0")) return null;
  const file = normalize(join(root, decoded));
  return file === root || file.startsWith(root + sep) ? file : null;
}

async function answer(request, response) {
  const { pathname } = new URL(request.url, "http://localhost");
  const isApi = pathname.startsWith("/api/");
  if (request.method !== "GET") {
    response.writeHead(isApi ? 501 : 405).end();
    return;
  }
  const file = isApi
    ? inside(api, `${pathname.slice("/api/".length)}.json`)
    : inside(
        wwwroot,
        pathname.endsWith("/") ? `${pathname}index.html` : pathname,
      );
  try {
    if (!file) throw new Error("outside");
    const body = await readFile(file);
    response.writeHead(200, {
      "Content-Type": types[extname(file)] ?? "application/octet-stream",
      "Cache-Control": "no-store",
    });
    response.end(body);
  } catch {
    response.writeHead(404).end();
  }
}

// Started only when run as a script, so the tests can import inside().
if (resolve(process.argv[1] ?? "") === fileURLToPath(import.meta.url)) {
  const port = Number(process.argv[2] ?? 8500);
  if (!Number.isInteger(port) || port < 1 || port > 65535) {
    console.error(`Invalid port: ${process.argv[2]}`);
    process.exit(1);
  }
  createServer(answer).listen(port, "127.0.0.1", () =>
    console.log(`Sample dashboard: http://127.0.0.1:${port}/`),
  );
}
