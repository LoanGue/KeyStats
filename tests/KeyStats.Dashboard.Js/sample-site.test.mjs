// Path containment of the sample site server (tools/sample-site/serve.mjs).

import assert from "node:assert/strict";
import { join } from "node:path";
import { test } from "node:test";

import { inside } from "../../tools/sample-site/serve.mjs";

const root = join("C:", "sample", "root");

test("a path under the root resolves to its file", () => {
  assert.equal(inside(root, "/js/main.js"), join(root, "js", "main.js"));
  assert.equal(inside(root, "/a%20b.json"), join(root, "a b.json"));
});

test("paths that leave the root are refused", () => {
  for (const path of [
    "/../secret.txt",
    "/%2e%2e/secret.txt",
    "/%2e%2e%2fsecret.txt",
    "/..%5c..%5csecret.txt",
    "/a/../../secret.txt",
  ])
    assert.equal(inside(root, path), null, path);
});

test("a NUL byte or a malformed escape is refused instead of throwing", () => {
  assert.equal(inside(root, "/main.js%00.png"), null);
  assert.equal(inside(root, "/%E0%A4%A"), null);
});
