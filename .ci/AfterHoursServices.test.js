"use strict";

const assert = require("node:assert/strict");
const { spawn } = require("node:child_process");
const { once } = require("node:events");
const fs = require("node:fs/promises");
const os = require("node:os");
const path = require("node:path");
const { createInterface } = require("node:readline");
const { test } = require("node:test");

const sample = path.resolve(__dirname, "../Samples~/AfterHours");

async function startService(t, file, variables) {
  const child = spawn(process.execPath, [path.join(sample, "LocalServices", file)], {
    env: { ...process.env, ...variables },
    stdio: ["ignore", "pipe", "inherit"],
    windowsHide: true,
  });
  t.after(async () => {
    if (child.exitCode !== null || child.signalCode !== null) return;
    const done = once(child, "exit");
    child.kill();
    await done;
  });
  const lines = createInterface({ input: child.stdout });
  for await (const line of lines) {
    const match = line.match(/listening on .*:(\d+)/);
    if (match) return Number(match[1]);
  }
  throw new Error(file + " exited before announcing a port");
}

test("content host streams the manifest, injects one failure and stays available", { timeout: 10000 }, async (t) => {
  const root = await fs.mkdtemp(path.join(os.tmpdir(), "TritoneHost-"));
  t.after(() => fs.rm(root, { recursive: true, force: true }));
  const bytes = Buffer.alloc(512 * 1024, 42);
  await fs.writeFile(path.join(root, "manifest.json"), "{}");
  await fs.writeFile(path.join(root, "sample.bundle"), bytes);
  const port = await startService(t, "content-host.js", {
    AFTER_HOURS_CONTENT_PORT: "0",
    AFTER_HOURS_CONTENT_ROOT: root,
    AFTER_HOURS_CORRUPT_FIRST_BUNDLE: "1",
  });
  const url = "http://127.0.0.1:" + port + "/";
  assert.equal((await fetch(url + "missing")).status, 404);
  assert.equal((await fetch(url + "%00")).status, 400);
  assert.equal(await (await fetch(url + "manifest.json")).text(), "{}");
  const download = async () => Buffer.from(await (await fetch(url + "sample.bundle")).arrayBuffer());
  const first = await download();
  first[0] ^= 0xff;
  assert.ok(first.equals(bytes));
  assert.ok((await download()).equals(bytes));
});
