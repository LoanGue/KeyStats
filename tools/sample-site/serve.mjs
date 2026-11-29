// Serves the dashboard pages with sample /api/* data, to check them in a browser without the
// WebView2 host. Pages come straight from src/KeyStats.Dashboard/wwwroot, so an edit shows on
// reload. GET /api/<route> answers api/<route>.json; the query string is ignored. Write routes
// (POST) are not simulated. Listens on 127.0.0.1 only.
//
//   node tools/sample-site/serve.mjs [port]     (default 8500)

import { readFile } from "node:fs/promises";
import { createServer } from "node:http";
import { extname, join, normalize, sep } from "node:path";
import { fileURLToPath } from "node:url";

const here = fileURLToPath(new URL(".", import.meta.url));
const wwwroot = join(here, "..", "..", "src", "KeyStats.Dashboard", "wwwroot");
const api = join(here, "api");
const port = Number(process.argv[2] ?? 8500);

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

/** Path of the file under root for the URL path, or null when it leaves root. */
function inside(root, path) {
  const file = normalize(join(root, decodeURIComponent(path)));
  return file === root || file.startsWith(root + sep) ? file : null;
}

async function answer(request, response) {
  const { pathname } = new URL(request.url, "http://localhost");
  const isApi = pathname.startsWith("/api/");
  const file = isApi
    ? inside(api, `${pathname.slice("/api/".length)}.json`)
    : inside(
        wwwroot,
        pathname.endsWith("/") ? `${pathname}index.html` : pathname,
      );
  if (request.method !== "GET" || !file) {
    response.writeHead(isApi ? 501 : 405).end();
    return;
  }
  try {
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

createServer(answer).listen(port, "127.0.0.1", () =>
  console.log(`Sample dashboard: http://127.0.0.1:${port}/`),
);
